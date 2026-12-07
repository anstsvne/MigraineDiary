<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import DiaryIcon from '@/components/diary/DiaryIcon.vue'

import { getMigraineAttacks } from '@/api/migraineAttacks'

import { getSymptoms, getTriggers, getMedications } from '@/api/references'

import { getSymptomLabel, getTriggerLabel } from '@/utils/referenceLabels'

import type { MigraineAttack, MigraineAttackFilter, PainLocation } from '@/types/migraineAttack'

import type { Symptom, Trigger, Medication } from '@/types/reference'

// Используем единый контракт фильтрации запросов.
type AttackSearchFilters = Pick<
  MigraineAttackFilter,
  | 'fromDate'
  | 'toDate'
  | 'minIntensity'
  | 'maxIntensity'
  | 'minDurationMinutes'
  | 'maxDurationMinutes'
  | 'painLocation'
  | 'symptomId'
  | 'triggerId'
  | 'medicationId'
>

// История приступов
const attacks = ref<MigraineAttack[]>([])
const loading = ref(false)
const errorMessage = ref('')

// Пагинация
const currentPage = ref(1)
const pageSize = ref(10)
const totalCount = ref(0)
const totalPages = ref(0)

// Справочники
const symptomOptions = ref<Symptom[]>([])
const triggerOptions = ref<Trigger[]>([])
const medicationOptions = ref<Medication[]>([])

const referencesLoading = ref(false)
const referencesError = ref('')

// Поля формы фильтрации
const filterDraft = reactive({
  from: '',
  to: '',
  minIntensity: '' as number | '',
  maxIntensity: '' as number | '',
  minDurationMinutes: '' as number | '',
  maxDurationMinutes: '' as number | '',
  painLocation: '' as PainLocation | '',
  symptomId: '',
  triggerId: '',
  medicationId: '',
})

// Применённые фильтры
const activeFilters = ref<AttackSearchFilters>({})
const filterError = ref('')

// Сортировка независима от черновика фильтров и применяется ко всей выборке.
const sortOptions = {
  'date-desc': { sortBy: 'date', sortDirection: 'desc', label: 'Сначала новые' },
  'date-asc': { sortBy: 'date', sortDirection: 'asc', label: 'Сначала старые' },
  'intensity-desc': { sortBy: 'intensity', sortDirection: 'desc', label: 'Интенсивность: по убыванию' },
  'intensity-asc': { sortBy: 'intensity', sortDirection: 'asc', label: 'Интенсивность: по возрастанию' },
  'duration-desc': { sortBy: 'duration', sortDirection: 'desc', label: 'Продолжительность: по убыванию' },
  'duration-asc': { sortBy: 'duration', sortDirection: 'asc', label: 'Продолжительность: по возрастанию' },
} as const
const sortOrder = ref<keyof typeof sortOptions>('date-desc')

const painLocations: Record<PainLocation, string> = {
  LeftSide: 'Левая сторона',
  RightSide: 'Правая сторона',
  BothSides: 'Обе стороны',
  Forehead: 'Лоб',
  Temples: 'Виски',
  Occiput: 'Затылок',
  Other: 'Другое',
}

const hasActiveFilters = computed(() => Object.keys(activeFilters.value).length > 0)
const activeFilterCount = computed(() => Object.keys(activeFilters.value).length)
const filtersExpanded = ref(true)

// Сортировка справочников по русским названиям
const sortedSymptoms = computed(() =>
  [...symptomOptions.value].sort((a, b) =>
    getSymptomLabel(a.name).localeCompare(getSymptomLabel(b.name), 'ru'),
  ),
)

const sortedTriggers = computed(() =>
  [...triggerOptions.value].sort((a, b) =>
    getTriggerLabel(a.name).localeCompare(getTriggerLabel(b.name), 'ru'),
  ),
)

const sortedMedications = computed(() =>
  [...medicationOptions.value].sort((a, b) => a.name.localeCompare(b.name, 'ru')),
)

// Даты без точного времени форматируем в UTC, чтобы не смещать календарный день.
const dateOnlyFormatter = new Intl.DateTimeFormat('ru-RU', {
  day: 'numeric',
  month: 'long',
  year: 'numeric',
  timeZone: 'UTC',
})

// При наличии точного времени сохраняем прежнее отображение в часовом поясе пользователя.
const dateTimeFormatter = new Intl.DateTimeFormat('ru-RU', {
  day: '2-digit',
  month: 'long',
  year: 'numeric',
  hour: '2-digit',
  minute: '2-digit',
})

function formatAttackMoment(dateOnly: string, timestamp: string | null): string {
  if (timestamp) {
    const exactDateTime = new Date(timestamp)
    if (!Number.isNaN(exactDateTime.getTime())) {
      return dateTimeFormatter.format(exactDateTime)
    }
  }

  // startDate/endDate приходят из API как YYYY-MM-DD. Не используем
  // new Date(dateOnly) без явного UTC-форматирования.
  const calendarDate = /^\d{4}-\d{2}-\d{2}$/.test(dateOnly)
    ? new Date(`${dateOnly}T00:00:00Z`)
    : new Date(dateOnly)

  if (Number.isNaN(calendarDate.getTime())) {
    return 'Дата не указана'
  }

  return `${dateOnlyFormatter.format(calendarDate)} · Время не указано`
}

function formatDuration(minutes: number): string {
  const rounded = Math.round(minutes)

  if (rounded < 60) {
    return `${rounded} мин`
  }

  const hours = Math.floor(rounded / 60)
  const remainingMinutes = rounded % 60

  return remainingMinutes ? `${hours} ч ${remainingMinutes} мин` : `${hours} ч`
}

function getIntensityClass(intensity: number): string {
  if (intensity <= 3) return 'intensity-low'
  if (intensity <= 6) return 'intensity-medium'
  return 'intensity-high'
}

// Загрузка справочников
async function loadReferences() {
  referencesLoading.value = true
  referencesError.value = ''

  try {
    const [symptoms, triggers, medications] = await Promise.all([
      getSymptoms(),
      getTriggers(),
      getMedications(),
    ])

    symptomOptions.value = symptoms
    triggerOptions.value = triggers
    medicationOptions.value = medications
  } catch (error) {
    referencesError.value =
      error instanceof Error ? error.message : 'Не удалось загрузить справочники.'
  } finally {
    referencesLoading.value = false
  }
}

// Подготовка фильтров
function buildFilters(): AttackSearchFilters {
  const filters: AttackSearchFilters = {}

  // Передаём даты в формате YYYY-MM-DD. Новый API проверяет
  // пересечение календарных интервалов приступа и фильтра.
  if (filterDraft.from) {
    filters.fromDate = filterDraft.from
  }

  if (filterDraft.to) {
    filters.toDate = filterDraft.to
  }

  if (typeof filterDraft.minIntensity === 'number') {
    filters.minIntensity = filterDraft.minIntensity
  }

  if (typeof filterDraft.maxIntensity === 'number') {
    filters.maxIntensity = filterDraft.maxIntensity
  }

  if (typeof filterDraft.minDurationMinutes === 'number') {
    filters.minDurationMinutes = filterDraft.minDurationMinutes
  }

  if (typeof filterDraft.maxDurationMinutes === 'number') {
    filters.maxDurationMinutes = filterDraft.maxDurationMinutes
  }

  if (filterDraft.painLocation) {
    filters.painLocation = filterDraft.painLocation
  }

  if (filterDraft.symptomId) {
    filters.symptomId = filterDraft.symptomId
  }

  if (filterDraft.triggerId) {
    filters.triggerId = filterDraft.triggerId
  }

  if (filterDraft.medicationId) {
    filters.medicationId = filterDraft.medicationId
  }

  return filters
}

// Список и фильтры используют общий API-клиент.
function fetchAttacks(filters: AttackSearchFilters, page: number, size: number) {
  const { sortBy, sortDirection } = sortOptions[sortOrder.value]
  return getMigraineAttacks({ ...filters, sortBy, sortDirection, page, pageSize: size })
}

let latestRequestId = 0

// Загрузка приступов
async function loadAttacks() {
  const requestId = ++latestRequestId

  loading.value = true
  errorMessage.value = ''

  try {
    const response = await fetchAttacks(activeFilters.value, currentPage.value, pageSize.value)

    if (requestId !== latestRequestId) return

    attacks.value = response.items
    totalCount.value = response.totalCount
    totalPages.value = response.totalPages
  } catch (error) {
    if (requestId !== latestRequestId) return

    attacks.value = []
    totalCount.value = 0
    totalPages.value = 0

    errorMessage.value =
      error instanceof Error ? error.message : 'Не удалось загрузить историю приступов.'
  } finally {
    if (requestId === latestRequestId) {
      loading.value = false
    }
  }
}

// Применение фильтров
function applyFilters() {
  filterError.value = ''

  if (filterDraft.from && filterDraft.to && filterDraft.from > filterDraft.to) {
    filterError.value = 'Начало периода не может быть позже его окончания.'
    return
  }

  if (
    typeof filterDraft.minIntensity === 'number' &&
    typeof filterDraft.maxIntensity === 'number' &&
    filterDraft.minIntensity > filterDraft.maxIntensity
  ) {
    filterError.value = 'Минимальная интенсивность не может быть больше максимальной.'
    return
  }

  const minDuration = filterDraft.minDurationMinutes
  const maxDuration = filterDraft.maxDurationMinutes
  if (
    [minDuration, maxDuration].some(
      (value) => value !== '' && (typeof value !== 'number' || !Number.isFinite(value) || value < 0),
    )
  ) {
    filterError.value = 'Продолжительность должна быть неотрицательным числом минут.'
    return
  }

  if (typeof minDuration === 'number' && typeof maxDuration === 'number' && minDuration > maxDuration) {
    filterError.value = 'Минимальная продолжительность не может быть больше максимальной.'
    return
  }

  activeFilters.value = buildFilters()
  currentPage.value = 1

  void loadAttacks()
}

// Сброс фильтров
function resetFilters() {
  filterDraft.from = ''
  filterDraft.to = ''
  filterDraft.minIntensity = ''
  filterDraft.maxIntensity = ''
  filterDraft.minDurationMinutes = ''
  filterDraft.maxDurationMinutes = ''
  filterDraft.painLocation = ''
  filterDraft.symptomId = ''
  filterDraft.triggerId = ''
  filterDraft.medicationId = ''

  activeFilters.value = {}
  filterError.value = ''
  currentPage.value = 1

  void loadAttacks()
}

// Переход между страницами
function changePage(page: number) {
  if (loading.value || page < 1 || page > totalPages.value) {
    return
  }

  currentPage.value = page
  void loadAttacks()
}

function changePageSize() {
  currentPage.value = 1
  void loadAttacks()
}

function changeSortOrder() {
  currentPage.value = 1
  void loadAttacks()
}

onMounted(() => {
  void loadReferences()
  void loadAttacks()
})
</script>

<template>
  <div class="attacks-page">
    <header class="page-heading">
      <p class="eyebrow">ЛИЧНЫЙ ДНЕВНИК</p>
      <h1>История приступов</h1>
      <p class="page-subtitle">
        Все записи о мигрени, самочувствии и возможных причинах приступов.
      </p>
    </header>

    <section class="filters-panel panel" aria-label="Фильтры истории приступов">
      <button
        type="button"
        class="filter-toggle"
        :aria-expanded="filtersExpanded"
        aria-controls="history-filter-content"
        @click="filtersExpanded = !filtersExpanded"
      >
        <span class="filter-heading">
          <span class="filter-symbol" aria-hidden="true"><DiaryIcon name="chart" :size="21" /></span>
          <span class="filter-heading-text">
            <strong>Фильтры</strong>
            <small>Найдите записи по дате, интенсивности и другим параметрам</small>
          </span>
        </span>
        <span class="filter-toggle-end">
          <span v-if="activeFilterCount" class="filter-count">Активно: {{ activeFilterCount }}</span>
          <span class="toggle-label">{{ filtersExpanded ? 'Свернуть' : 'Развернуть' }}</span>
          <DiaryIcon name="right" :size="20" class="toggle-chevron" :class="{ expanded: filtersExpanded }" />
        </span>
      </button>

      <div id="history-filter-content" v-show="filtersExpanded" class="filter-content">
        <form @submit.prevent="applyFilters">
          <div class="filters-grid">
            <div class="filter-field">
              <label for="filter-from">Дата с</label>
              <input id="filter-from" v-model="filterDraft.from" type="date" />
            </div>

            <div class="filter-field">
              <label for="filter-to">Дата по</label>
              <input id="filter-to" v-model="filterDraft.to" type="date" />
            </div>

            <div class="filter-field">
              <label for="filter-min-intensity">Интенсивность от</label>
              <select id="filter-min-intensity" v-model.number="filterDraft.minIntensity">
                <option value="">Любая</option>
                <option v-for="level in 10" :key="level" :value="level">{{ level }}</option>
              </select>
            </div>

            <div class="filter-field">
              <label for="filter-max-intensity">Интенсивность до</label>
              <select id="filter-max-intensity" v-model.number="filterDraft.maxIntensity">
                <option value="">Любая</option>
                <option v-for="level in 10" :key="level" :value="level">{{ level }}</option>
              </select>
            </div>

            <div class="filter-field">
              <label for="filter-min-duration">Мин. продолжительность, мин</label>
              <input
                id="filter-min-duration"
                v-model.number="filterDraft.minDurationMinutes"
                type="number"
                min="0"
                step="any"
                placeholder="Без ограничения"
                aria-describedby="duration-filter-hint"
              />
            </div>

            <div class="filter-field">
              <label for="filter-max-duration">Макс. продолжительность, мин</label>
              <input
                id="filter-max-duration"
                v-model.number="filterDraft.maxDurationMinutes"
                type="number"
                min="0"
                step="any"
                placeholder="Без ограничения"
                aria-describedby="duration-filter-hint"
              />
            </div>

            <div class="filter-field location-filter">
              <label for="filter-location">Локализация боли</label>
              <select id="filter-location" v-model="filterDraft.painLocation">
                <option value="">Любая локализация</option>
                <option v-for="(label, value) in painLocations" :key="value" :value="value">
                  {{ label }}
                </option>
              </select>
            </div>

            <div class="filter-field">
              <label for="filter-symptom">Симптом</label>
              <select
                id="filter-symptom"
                v-model="filterDraft.symptomId"
                :disabled="referencesLoading || !!referencesError"
              >
                <option value="">Любой симптом</option>
                <option v-for="symptom in sortedSymptoms" :key="symptom.id" :value="symptom.id">
                  {{ getSymptomLabel(symptom.name) }}
                </option>
              </select>
            </div>

            <div class="filter-field">
              <label for="filter-trigger">Триггер</label>
              <select
                id="filter-trigger"
                v-model="filterDraft.triggerId"
                :disabled="referencesLoading || !!referencesError"
              >
                <option value="">Любой триггер</option>
                <option v-for="trigger in sortedTriggers" :key="trigger.id" :value="trigger.id">
                  {{ getTriggerLabel(trigger.name) }}
                </option>
              </select>
            </div>

            <div class="filter-field">
              <label for="filter-medication">Препарат</label>
              <select
                id="filter-medication"
                v-model="filterDraft.medicationId"
                :disabled="referencesLoading || !!referencesError"
              >
                <option value="">Любой препарат</option>
                <option v-for="medication in sortedMedications" :key="medication.id" :value="medication.id">
                  {{ medication.name }}
                </option>
              </select>
            </div>
          </div>

          <p id="duration-filter-hint" class="reference-state">
            Фильтр по продолжительности учитывает только приступы с известным временем начала и окончания.
            60 мин = 1 ч.
          </p>

          <p v-if="referencesLoading" class="reference-state" role="status">Загрузка справочников...</p>

          <div v-if="referencesError" class="filter-error" role="alert">
            <p>{{ referencesError }}</p>
            <button type="button" class="secondary-button" :disabled="referencesLoading" @click="loadReferences">
              Повторить загрузку справочников
            </button>
          </div>

          <p v-if="filterError" class="filter-error" role="alert">{{ filterError }}</p>

          <div class="filter-actions">
            <button type="button" class="secondary-button reset-button" @click="resetFilters">
              Сбросить
            </button>
            <button type="submit" class="primary-button">Применить фильтры</button>
          </div>
        </form>
      </div>
    </section>

    <div class="list-toolbar">
      <div class="summary" aria-live="polite">
        <span>{{ hasActiveFilters ? 'Найдено записей' : 'Всего приступов' }}</span>
        <strong>{{ totalCount }}</strong>
      </div>

      <div class="sort-field">
        <label for="attack-sort">Сортировка</label>
        <select id="attack-sort" v-model="sortOrder" @change="changeSortOrder" :aria-describedby="sortOptions[sortOrder].sortBy === 'duration' ? 'attack-sort-hint' : undefined">
          <option v-for="(option, key) in sortOptions" :key="key" :value="key">{{ option.label }}</option>
        </select>
      </div>

      <div class="page-size-field">
        <label for="page-size">Записей на странице</label>
        <select id="page-size" v-model.number="pageSize" :disabled="loading" @change="changePageSize">
          <option :value="5">5</option>
          <option :value="10">10</option>
          <option :value="20">20</option>
        </select>
      </div>
    </div>

    <p v-if="sortOptions[sortOrder].sortBy === 'duration'" id="attack-sort-hint" class="sort-hint">
      Приступы с неизвестной продолжительностью отображаются в конце списка.
    </p>

    <div v-if="loading" class="state-panel panel" role="status">
      <span class="spinner" aria-hidden="true"></span>
      <h2>Загружаем историю</h2>
      <p>Получаем ваши записи из дневника...</p>
    </div>

    <div v-else-if="errorMessage" class="state-panel panel error-panel" role="alert">
      <div class="state-icon" aria-hidden="true">!</div>
      <h2>Не удалось загрузить записи</h2>
      <p>{{ errorMessage }}</p>
      <button type="button" class="secondary-button" @click="loadAttacks">Повторить попытку</button>
    </div>

    <div v-else-if="attacks.length === 0" class="state-panel panel">
      <div class="state-icon" aria-hidden="true"><DiaryIcon name="brain" :size="32" /></div>
      <template v-if="hasActiveFilters">
        <h2>Приступы не найдены</h2>
        <p>По выбранным условиям записей нет. Попробуйте изменить фильтры.</p>
        <button type="button" class="secondary-button" @click="resetFilters">Сбросить фильтры</button>
      </template>
      <template v-else>
        <h2>Записей пока нет</h2>
        <p>Когда вы отметите первый приступ в календаре, он появится здесь.</p>
      </template>
    </div>

    <template v-else>
      <div class="attacks-list">
        <RouterLink
          v-for="attack in attacks"
          :key="attack.id"
          :to="{ name: 'migraine-attack-details', params: { id: attack.id } }"
          class="attack-card panel attack-card-link"
          :aria-label="`Подробности приступа: ${formatAttackMoment(attack.startDate, attack.startAt)}, боль ${attack.intensity} из 10`"
        >
          <div class="attack-top">
            <div class="attack-heading-group">
              <div class="attack-icon" aria-hidden="true"><DiaryIcon name="brain" :size="24" /></div>
              <div class="attack-title">
                <p class="card-label">Начало приступа</p>
                <h2>{{ formatAttackMoment(attack.startDate, attack.startAt) }}</h2>
              </div>
            </div>
            <span class="intensity-badge" :class="getIntensityClass(attack.intensity)">
              {{ attack.intensity }}/10 <span>боль</span>
            </span>
          </div>

          <div class="attack-details">
            <div class="detail">
              <div class="detail-icon" aria-hidden="true"><DiaryIcon name="calendar" :size="18" /></div>
              <div>
                <span>Окончание</span>
                <strong>{{ formatAttackMoment(attack.endDate, attack.endAt) }}</strong>
              </div>
            </div>
            <div class="detail">
              <div class="detail-icon" aria-hidden="true"><DiaryIcon name="clock" :size="18" /></div>
              <div>
                <span>Продолжительность</span>
                <strong>{{ attack.durationMinutes == null ? 'Не рассчитана' : formatDuration(attack.durationMinutes) }}</strong>
              </div>
            </div>
            <div class="detail">
              <div class="detail-icon" aria-hidden="true"><DiaryIcon name="brain" :size="18" /></div>
              <div>
                <span>Локализация боли</span>
                <strong>{{ painLocations[attack.painLocation] ?? attack.painLocation }}</strong>
              </div>
            </div>
          </div>

          <p v-if="attack.painLocationDescription" class="description">
            {{ attack.painLocationDescription }}
          </p>

          <div v-if="attack.notes" class="notes">
            <span class="info-label">Заметки</span>
            <p>{{ attack.notes }}</p>
          </div>

          <div
            v-if="attack.symptoms.length || attack.triggers.length || attack.medications.length"
            class="additional-info"
          >
            <div v-if="attack.symptoms.length" class="related-row">
              <span class="info-label">Симптомы</span>
              <p>{{ attack.symptoms.map((item) => getSymptomLabel(item.name)).join(', ') }}</p>
            </div>
            <div v-if="attack.triggers.length" class="related-row">
              <span class="info-label">Триггеры</span>
              <p>{{ attack.triggers.map((item) => getTriggerLabel(item.name)).join(', ') }}</p>
            </div>
            <div v-if="attack.medications.length" class="related-row">
              <span class="info-label">Препараты</span>
              <p>{{ attack.medications.map((item) => item.name).join(', ') }}</p>
            </div>
          </div>

          <div class="card-footer">
            <span class="details-link" aria-hidden="true">
              Подробнее о приступе
              <DiaryIcon name="right" :size="18" />
            </span>
          </div>
        </RouterLink>
      </div>

      <nav v-if="totalPages > 1" class="pagination" aria-label="Страницы истории приступов">
        <button
          type="button"
          class="secondary-button"
          :disabled="currentPage === 1 || loading"
          @click="changePage(currentPage - 1)"
        >
          <DiaryIcon name="left" :size="17" /> Назад
        </button>
        <span>Страница {{ currentPage }} из {{ totalPages }}</span>
        <button
          type="button"
          class="secondary-button"
          :disabled="currentPage === totalPages || loading"
          @click="changePage(currentPage + 1)"
        >
          Вперёд <DiaryIcon name="right" :size="17" />
        </button>
      </nav>
    </template>
  </div>
</template>


<style scoped>
.attacks-page {
  width: 100%;
  max-width: 1100px;
  margin-inline: auto;
  min-width: 0;
  color: var(--md-dark, #352445);
}

.page-heading { margin-bottom: 27px; }
.eyebrow {
  margin: 0;
  color: var(--md-primary, #8051b7);
  font-size: 11px;
  font-weight: 750;
  letter-spacing: 1.5px;
}
.page-heading h1 {
  margin: 6px 0 7px;
  font-size: clamp(29px, 4vw, 40px);
  font-weight: 750;
  letter-spacing: -1.3px;
  line-height: 1.2;
}
.page-subtitle {
  margin: 0;
  color: var(--md-muted, #796a88);
  line-height: 1.6;
  font-size: 15px;
}
.panel {
  min-width: 0;
  background: var(--md-card, #fff);
  border: 1px solid var(--md-border, #e6d9ef);
  border-radius: 24px;
  box-shadow: 0 5px 20px #4b2c7010;
}

/* Фильтрация */
.filters-panel { margin-bottom: 22px; overflow: hidden; }
.filter-toggle {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  width: 100%;
  border: 0;
  padding: 21px 24px;
  text-align: left;
  color: var(--md-dark, #352445);
  background: transparent;
  font: inherit;
  cursor: pointer;
}
.filter-toggle:hover { background: #faf6fdf0; }
.filter-heading, .filter-toggle-end { display: flex; align-items: center; gap: 12px; min-width: 0; }
.filter-heading-text { display: grid; gap: 3px; min-width: 0; }
.filter-heading-text strong { font-size: 18px; font-weight: 750; }
.filter-heading-text small { font-size: 12px; color: var(--md-muted, #796a88); line-height: 1.5; }
.filter-symbol {
  display: grid;
  place-items: center;
  flex: 0 0 43px;
  height: 43px;
  border-radius: 15px;
  color: var(--md-primary, #8051b7);
  background: var(--md-soft, #f3e7fb);
}
.toggle-label { color: var(--md-primary, #8051b7); font-size: 13px; font-weight: 650; white-space: nowrap; }
.toggle-chevron { color: var(--md-primary, #8051b7); transition: transform .18s ease; flex-shrink: 0; }
.toggle-chevron.expanded { transform: rotate(90deg); }
.filter-count {
  padding: 6px 10px;
  border-radius: 999px;
  background: #efe3fa;
  color: #7448a8;
  font-size: 12px;
  font-weight: 700;
  white-space: nowrap;
}
.filter-content { padding: 22px 24px 24px; border-top: 1px solid var(--md-border, #e6d9ef); }
.filters-grid {
  display: grid;
  grid-template-columns: repeat(4, minmax(0, 1fr));
  gap: 18px 16px;
}
.filter-field { display: flex; flex-direction: column; min-width: 0; gap: 8px; }
.filter-field label, .page-size-field label, .sort-field label {
  color: var(--md-muted, #796a88);
  font-size: 12px;
  font-weight: 650;
}
.filter-field input, .filter-field select, .page-size-field select, .sort-field select {
  display: block;
  box-sizing: border-box;
  min-width: 0;
  width: 100%;
  min-height: 46px;
  padding: 11px 13px;
  background: #fffafd;
  color: var(--md-dark, #352445);
  border: 1px solid var(--md-border, #e6d9ef);
  border-radius: 13px;
  font: inherit;
  font-size: 14px;
  transition: border-color .15s, box-shadow .15s;
}
.filter-field input:focus-visible, .filter-field select:focus-visible, .page-size-field select:focus-visible, .sort-field select:focus-visible {
  outline: 2px solid #b78ada;
  outline-offset: 2px;
}
.filter-field select:disabled { opacity: .55; cursor: not-allowed; }
.location-filter { grid-column: span 2; }
.reference-state { margin: 16px 0 0; color: var(--md-muted, #796a88); font-size: 13px; }
.filter-error {
  margin: 18px 0 0;
  padding: 13px 15px;
  color: #872e55;
  background: #fff0f5;
  border: 1px solid #f4cbdd;
  border-radius: 12px;
  font-size: 13px;
  line-height: 1.5;
}
.filter-error p { margin: 0 0 10px; }
.filter-actions { display: flex; justify-content: flex-end; gap: 12px; margin-top: 24px; }
.primary-button, .secondary-button {
  display: inline-flex;
  justify-content: center;
  align-items: center;
  gap: 7px;
  min-height: 44px;
  padding: 11px 19px;
  font: inherit;
  font-weight: 650;
  font-size: 14px;
  border-radius: 999px;
  cursor: pointer;
  transition: background .15s, box-shadow .15s;
}
.primary-button { color: #fff; background: linear-gradient(100deg, #9c70cd, #7548ad); border: 0; }
.primary-button:hover { box-shadow: 0 5px 15px #8e59b52f; }
.secondary-button { color: var(--md-primary, #8051b7); border: 1px solid var(--md-border, #e6d9ef); background: #fff; }
.secondary-button:hover:not(:disabled) { background: var(--md-soft, #f3e7fb); }
.secondary-button:disabled { opacity: .5; cursor: not-allowed; }
.primary-button:focus-visible, .secondary-button:focus-visible, .filter-toggle:focus-visible, .details-link:focus-visible { outline: 2px solid #8453b7; outline-offset: 3px; }

/* Результаты */
.list-toolbar { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 14px; margin: 0 0 18px; }
.summary { display: inline-flex; align-items: center; gap: 13px; padding: 13px 19px; background: var(--md-card, #fff); border: 1px solid var(--md-border, #e6d9ef); border-radius: 17px; }
.summary span { font-size: 13px; color: var(--md-muted, #796a88); }
.summary strong { font-size: 24px; line-height: 1; color: var(--md-primary, #8051b7); }
.sort-field { display: flex; align-items: center; gap: 10px; min-width: 0; flex-wrap: wrap; }
.sort-field select { width: auto; max-width: 100%; background: var(--md-card, #fff); }
.sort-hint { margin: -5px 0 18px; color: var(--md-muted, #796a88); font-size: 13px; }
.page-size-field { display: flex; align-items: center; gap: 12px; }
.page-size-field select { width: 78px; padding-right: 9px; background: var(--md-card, #fff); }

/* Карточка приступа */
.attacks-list { display: grid; gap: 16px; }
.attack-card { padding: 23px 24px 0; }
.attack-top { display: flex; align-items: flex-start; justify-content: space-between; gap: 14px; padding-bottom: 21px; }
.attack-heading-group { display: flex; align-items: center; gap: 15px; min-width: 0; }
.attack-icon { display: grid; flex: 0 0 51px; width: 51px; height: 51px; place-items: center; border-radius: 18px; color: var(--md-primary, #8051b7); background: #f3e7fb; }
.attack-title { min-width: 0; }
.card-label { margin: 0 0 6px; font-size: 11px; color: var(--md-muted, #796a88); font-weight: 650; letter-spacing: .3px; }
.attack-title h2 { margin: 0; font-size: clamp(16px, 1.7vw, 19px); line-height: 1.45; color: var(--md-dark, #352445); overflow-wrap: anywhere; }
.intensity-badge { display: inline-flex; align-items: baseline; gap: 5px; flex-shrink: 0; padding: 9px 14px; border-radius: 999px; font-size: 15px; font-weight: 750; white-space: nowrap; }
.intensity-badge span { font-size: 11px; font-weight: 650; }
.intensity-low { background: #f1e4fa; color: #8653b7; }
.intensity-medium { background: #e6caf4; color: #633397; }
.intensity-high { background: #8453b7; color: #fff; }
.attack-details { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 12px; }
.detail { display: flex; align-items: flex-start; gap: 10px; min-width: 0; padding: 16px 13px; border-radius: 15px; background: #fbf7fe; }
.detail-icon { color: #9b71c8; flex: 0 0 21px; margin-top: 1px; }
.detail > div:last-child { display: grid; gap: 6px; min-width: 0; }
.detail span, .info-label { color: var(--md-muted, #796a88); font-size: 11px; font-weight: 650; }
.detail strong { color: var(--md-dark, #352445); font-size: 13px; font-weight: 650; line-height: 1.5; overflow-wrap: anywhere; }
.description { padding: 0 2px; margin: 17px 0 0; color: var(--md-muted, #796a88); font-size: 13px; line-height: 1.7; overflow-wrap: anywhere; }
.notes { margin-top: 16px; padding: 14px 16px; background: #f8f1fc; border-radius: 14px; }
.notes p { margin: 6px 0 0; color: var(--md-dark, #352445); font-size: 13px; line-height: 1.65; white-space: pre-wrap; overflow-wrap: anywhere; }
.additional-info { display: grid; grid-template-columns: repeat(auto-fit, minmax(160px, 1fr)); gap: 15px; margin-top: 17px; padding: 16px 2px 3px; border-top: 1px solid var(--md-border, #e6d9ef); }
.related-row { min-width: 0; }
.related-row p { margin: 6px 0 0; color: var(--md-dark, #352445); font-size: 13px; line-height: 1.6; overflow-wrap: anywhere; }
.card-footer { display: flex; justify-content: flex-end; margin-top: 20px; padding: 13px 0; border-top: 1px solid var(--md-border, #e6d9ef); }
.details-link { display: inline-flex; align-items: center; gap: 8px; text-decoration: none; color: var(--md-primary, #8051b7); font-size: 13px; font-weight: 700; border-radius: 6px; padding: 3px; }
.details-link:hover { text-decoration: underline; }
.details-link svg { flex-shrink: 0; }

/* Загрузка и пустые состояния */
.state-panel { display: grid; justify-items: center; gap: 10px; padding: 60px 24px; text-align: center; }
.state-panel h2 { font-size: 19px; margin: 3px 0 0; }
.state-panel p { margin: 0 0 10px; color: var(--md-muted, #796a88); line-height: 1.6; max-width: 420px; }
.state-icon { width: 65px; height: 65px; display: grid; place-items: center; border-radius: 50%; color: var(--md-primary, #8051b7); background: var(--md-soft, #f3e7fb); font-size: 26px; font-weight: 700; }
.error-panel .state-icon { color: #be4f70; background: #fff0f4; }
.spinner { width: 34px; height: 34px; border: 3px solid #e8d8f6; border-top-color: var(--md-primary, #8051b7); border-radius: 50%; animation: spin .75s linear infinite; }
@keyframes spin { to { transform: rotate(360deg); } }
.pagination { display: flex; align-items: center; justify-content: center; gap: 17px; margin: 28px 0 8px; }
.pagination > span { color: var(--md-muted, #796a88); font-size: 13px; text-align: center; }

@media (max-width: 1000px) {
  .filters-grid { grid-template-columns: repeat(2, minmax(0, 1fr)); }
}
@media (max-width: 750px) {
  .attack-details { grid-template-columns: 1fr; }
  .attack-top { align-items: flex-start; }
  .attack-card { padding: 20px 19px 0; }
  .filter-content { padding: 18px; }
  .filter-toggle { padding: 18px; }
  .location-filter { grid-column: auto; }
}
@media (max-width: 520px) {
  .page-heading { margin-bottom: 20px; }
  .page-heading h1 { font-size: 29px; }
  .page-subtitle { font-size: 13px; }
  .panel { border-radius: 20px; }
  .filter-toggle { gap: 10px; padding: 15px; }
  .filter-heading { gap: 10px; }
  .filter-heading-text strong { font-size: 16px; }
  .filter-heading-text small { font-size: 11px; }
  .filter-symbol { width: 37px; flex-basis: 37px; height: 37px; border-radius: 13px; }
  .filter-count, .toggle-label { display: none; }
  .filters-grid { grid-template-columns: 1fr; gap: 14px; }
  .filter-content { padding: 16px; }
  .filter-actions { flex-direction: column-reverse; }
  .filter-actions button { width: 100%; }
  .list-toolbar { flex-direction: column; align-items: stretch; }
  .summary { justify-content: space-between; }
  .sort-field { flex-direction: column; align-items: stretch; gap: 8px; }
  .sort-field select { width: 100%; }
  .page-size-field { justify-content: space-between; }
  .attack-top { flex-direction: column; gap: 14px; }
  .attack-icon { width: 44px; height: 44px; flex-basis: 44px; border-radius: 15px; }
  .attack-heading-group { gap: 12px; }
  .attack-title h2 { font-size: 16px; }
  .intensity-badge { margin-left: 55px; font-size: 13px; padding: 7px 12px; }
  .attack-card { padding: 18px 16px 0; }
  .detail { padding: 13px; }
  .card-footer { justify-content: flex-end; }
  .pagination { gap: 7px; }
  .pagination .secondary-button { padding: 10px 12px; font-size: 12px; }
  .pagination > span { font-size: 12px; }
}
@media (prefers-reduced-motion: reduce) {
  .toggle-chevron, .primary-button, .secondary-button { transition: none; }
  .spinner { animation: none; }
}

/* Вся карточка — одна доступная для клавиатуры ссылка. */
.attack-card-link {
  display: block;
  color: inherit;
  text-decoration: none;
  cursor: pointer;
  transition: box-shadow .2s ease, transform .2s ease, border-color .2s ease;
}
.attack-card-link:hover {
  border-color: #ba92dc;
  box-shadow: 0 12px 30px rgba(98, 56, 139, .15);
  transform: translateY(-2px);
}
.attack-card-link:focus-visible {
  outline: 3px solid #8e60c1;
  outline-offset: 3px;
}
.attack-card-link .details-link { pointer-events: none; }
@media (prefers-reduced-motion: reduce) {
  .attack-card-link { transition: none; }
  .attack-card-link:hover { transform: none; }
}
</style>
