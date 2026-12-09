<script setup lang="ts">
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'

import {
  deleteVitalMeasurement,
  getVitalMeasurementStatistics,
  getVitalMeasurements,
} from '@/api/vitalMeasurements'
import DiaryIcon from '@/components/diary/DiaryIcon.vue'
import VitalMeasurementDialog from '@/components/vitals/VitalMeasurementDialog.vue'
import type {
  BodyPosition,
  VitalMeasurement,
  VitalMeasurementStatistics,
  VitalMeasurementStatisticsPeriod,
  VitalMeasurementFilter,
} from '@/types/vitalMeasurement'

const route = useRoute()
const router = useRouter()
const measurementDialog = ref<InstanceType<typeof VitalMeasurementDialog> | null>(null)
const modalMode = computed<'create' | 'edit'>(() =>
  typeof route.query.edit === 'string' ? 'edit' : 'create',
)
const modalMeasurementId = computed(() =>
  typeof route.query.edit === 'string' ? route.query.edit : null,
)
const modalAttackId = computed(() =>
  typeof route.query.migraineAttackId === 'string' ? route.query.migraineAttackId : null,
)

function openCreate(): void {
  void router.push({ name: 'vital-measurements', query: { new: '1' } })
}
function openEdit(id: string): void {
  void router.push({ name: 'vital-measurements', query: { edit: id } })
}
function onDialogClosed(): void {
  if (route.query.new === '1' || typeof route.query.edit === 'string') {
    void router.replace({ name: 'vital-measurements' })
  }
}
function onDialogSaved(): void {
  void loadMeasurements()
  void loadStatistics()
}

watch(
  () => [route.name, route.query.new, route.query.edit],
  async () => {
    if (route.name !== 'vital-measurements') return
    await nextTick()
    if (route.query.new === '1' || typeof route.query.edit === 'string') {
      await measurementDialog.value?.open()
    } else {
      measurementDialog.value?.close()
    }
  },
  { immediate: true },
)

const measurements = ref<VitalMeasurement[]>([])
const loading = ref(false)
const errorMessage = ref('')
const actionError = ref('')
const deletingId = ref<string | null>(null)

const currentPage = ref(1)
const pageSize = ref(10)
const totalCount = ref(0)
const totalPages = ref(0)

const rangeFields = [
  { min: 'minSystolicPressure', max: 'maxSystolicPressure', label: 'Верхнее давление' },
  { min: 'minDiastolicPressure', max: 'maxDiastolicPressure', label: 'Нижнее давление' },
  { min: 'minPulse', max: 'maxPulse', label: 'Пульс' },
] as const
function emptyFilters() {
  return {
    fromDate: '', toDate: '', minSystolicPressure: '' as string | number, maxSystolicPressure: '' as string | number,
    minDiastolicPressure: '' as string | number, maxDiastolicPressure: '' as string | number, minPulse: '' as string | number, maxPulse: '' as string | number,
    bodyPosition: '' as BodyPosition | '', attackLink: '',
  }
}
const draft = ref(emptyFilters())
const activeFilters = ref<VitalMeasurementFilter>({})
const filterError = ref('')
const hasFilters = computed(() => Object.keys(activeFilters.value).length > 0)
const sortOptions = [
  { value: 'date:desc', label: 'Сначала новые' },
  { value: 'date:asc', label: 'Сначала старые' },
  { value: 'systolicpressure:asc', label: 'Верхнее давление ↑' },
  { value: 'systolicpressure:desc', label: 'Верхнее давление ↓' },
  { value: 'diastolicpressure:asc', label: 'Нижнее давление ↑' },
  { value: 'diastolicpressure:desc', label: 'Нижнее давление ↓' },
  { value: 'pulse:asc', label: 'Пульс ↑' },
  { value: 'pulse:desc', label: 'Пульс ↓' },
]
const sortOrder = ref('date:desc')
function applyFilters() {
  filterError.value = ''
  const d = draft.value
  if (d.fromDate && d.toDate && d.fromDate > d.toDate) {
    filterError.value = 'Дата начала не может быть позже даты окончания.'
    return
  }
  const next: VitalMeasurementFilter = {}
  if (d.fromDate) next.fromDate = d.fromDate
  if (d.toDate) next.toDate = d.toDate
  for (const field of rangeFields) {
    const min = d[field.min] === '' ? undefined : Number(d[field.min])
    const max = d[field.max] === '' ? undefined : Number(d[field.max])
    if ([min, max].some(v => v !== undefined && (!Number.isSafeInteger(v) || v <= 0))) {
      filterError.value = `${field.label}: введите положительные целые числа.`
      return
    }
    if (min !== undefined && max !== undefined && min > max) {
      filterError.value = `${field.label}: минимум не может превышать максимум.`
      return
    }
    if (min !== undefined) next[field.min] = min
    if (max !== undefined) next[field.max] = max
  }
  if (d.bodyPosition) next.bodyPosition = d.bodyPosition
  if (d.attackLink) next.hasMigraineAttack = d.attackLink === 'linked'
  activeFilters.value = next
  currentPage.value = 1
  void loadMeasurements()
}
function resetFilters() {
  draft.value = emptyFilters()
  activeFilters.value = {}
  filterError.value = ''
  currentPage.value = 1
  void loadMeasurements()
}
function changeSort() {
  currentPage.value = 1
  void loadMeasurements()
}

let latestRequestId = 0
let latestStatisticsRequestId = 0

type StatisticsRange = '7' | '30' | '90' | 'all'

const statisticsRange = ref<StatisticsRange>('30')
const statisticsRangeOptions: { value: StatisticsRange; label: string }[] = [
  { value: '7', label: '7 дней' },
  { value: '30', label: '30 дней' },
  { value: '90', label: '90 дней' },
  { value: 'all', label: 'Всё время' },
]
const statistics = ref<VitalMeasurementStatistics | null>(null)
const statisticsLoading = ref(false)
const statisticsError = ref('')

const visibleCount = computed(() => measurements.value.length)
const linkedCount = computed(() =>
  measurements.value.filter((measurement) => measurement.migraineAttackId !== null).length,
)

function formatDate(value: string): string {
  return new Intl.DateTimeFormat('ru-RU', {
    day: 'numeric',
    month: 'long',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  }).format(new Date(value))
}

function bodyPositionLabel(position: BodyPosition | null): string {
  if (position === 'Sitting') return 'Сидя'
  if (position === 'Standing') return 'Стоя'
  if (position === 'Lying') return 'Лёжа'
  return 'Не указано'
}

function getStatisticsPeriod(): VitalMeasurementStatisticsPeriod {
  if (statisticsRange.value === 'all') return {}

  const to = new Date()
  const from = new Date(to.getTime() - Number(statisticsRange.value) * 24 * 60 * 60 * 1000)

  return { from: from.toISOString(), to: to.toISOString() }
}

async function loadStatistics(): Promise<void> {
  const requestId = ++latestStatisticsRequestId
  statisticsLoading.value = true
  statisticsError.value = ''

  try {
    const result = await getVitalMeasurementStatistics(getStatisticsPeriod())
    if (requestId !== latestStatisticsRequestId) return
    statistics.value = result
  } catch (error) {
    if (requestId !== latestStatisticsRequestId) return
    statistics.value = null
    statisticsError.value =
      error instanceof Error ? error.message : 'Не удалось загрузить статистику измерений.'
  } finally {
    if (requestId === latestStatisticsRequestId) statisticsLoading.value = false
  }
}

function formatStatistic(value: number | null): string {
  if (value === null) return '—'
  return new Intl.NumberFormat('ru-RU', { maximumFractionDigits: 1 }).format(value)
}

function formatRange(min: number | null, max: number | null): string {
  if (min === null || max === null) return '—'
  return String(min) + '–' + String(max)
}

function measurementCountLabel(count: number): string {
  const lastTwoDigits = count % 100
  if (lastTwoDigits >= 11 && lastTwoDigits <= 14) return 'измерений'
  switch (count % 10) {
    case 1: return 'измерение'
    case 2:
    case 3:
    case 4: return 'измерения'
    default: return 'измерений'
  }
}

watch(statisticsRange, () => {
  void loadStatistics()
})

async function loadMeasurements() {
  const requestId = ++latestRequestId
  loading.value = true
  errorMessage.value = ''

  try {
    const response = await getVitalMeasurements({
      page: currentPage.value,
      pageSize: pageSize.value,
      ...activeFilters.value,
      sortBy: sortOrder.value.split(':')[0] || 'date',
      sortDirection: sortOrder.value.endsWith(':asc') ? 'asc' : 'desc',
    })
    if (requestId !== latestRequestId) return

    measurements.value = response.items
    totalCount.value = response.totalCount
    totalPages.value = response.totalPages
  } catch (error) {
    if (requestId !== latestRequestId) return
    measurements.value = []
    totalCount.value = 0
    totalPages.value = 0
    errorMessage.value =
      error instanceof Error ? error.message : 'Не удалось загрузить историю измерений.'
  } finally {
    if (requestId === latestRequestId) loading.value = false
  }
}

function changePage(newPage: number) {
  if (loading.value || newPage < 1 || newPage > totalPages.value || newPage === currentPage.value) {
    return
  }
  currentPage.value = newPage
  void loadMeasurements()
}

function changePageSize() {
  currentPage.value = 1
  void loadMeasurements()
}

async function removeMeasurement(id: string) {
  if (deletingId.value !== null || loading.value) return

  const confirmed = window.confirm(
    'Удалить это измерение давления и пульса? Восстановить его будет невозможно.',
  )
  if (!confirmed) return

  deletingId.value = id
  actionError.value = ''

  try {
    await deleteVitalMeasurement(id)
    if (measurements.value.length === 1 && currentPage.value > 1) {
      currentPage.value -= 1
    }
    await loadMeasurements()
    await loadStatistics()
  } catch (error) {
    actionError.value = error instanceof Error ? error.message : 'Не удалось удалить измерение.'
  } finally {
    deletingId.value = null
  }
}

onMounted(() => {
  void loadMeasurements()
  void loadStatistics()
})
</script>

<template>
  <div class="vitals-page">
    <header class="vitals-hero">
      <div class="hero-copy">
        <span class="eyebrow">ЛИЧНЫЙ ДНЕВНИК</span>
        <h1>Давление и пульс</h1>
        <p>Следите за изменениями показателей и отмечайте их связь с приступами мигрени.</p>
        <button type="button" class="primary-button" @click="openCreate">
          <DiaryIcon name="plus" :size="19" />
          Добавить измерение
        </button>
      </div>
      <div class="hero-visual" aria-hidden="true">
        <span class="hero-orbit hero-orbit-outer"></span>
        <span class="hero-orbit hero-orbit-inner"></span>
        <div class="hero-symbol"><DiaryIcon name="pulse" :size="46" /></div>
      </div>
    </header>

    <section class="overview" aria-label="Сводка измерений">
      <div class="overview-card">
        <span class="overview-icon"><DiaryIcon name="history" :size="21" /></span>
        <div>
          <p>{{ hasFilters ? 'Найдено измерений' : 'Всего измерений' }}</p>
          <strong>{{ totalCount }}</strong>
        </div>
      </div>
      <div class="overview-card">
        <span class="overview-icon"><DiaryIcon name="pulse" :size="21" /></span>
        <div>
          <p>На этой странице</p>
          <strong>{{ visibleCount }}</strong>
        </div>
      </div>
      <div class="overview-card">
        <span class="overview-icon"><DiaryIcon name="brain" :size="21" /></span>
        <div>
          <p>Связаны с приступом на странице</p>
          <strong>{{ linkedCount }}</strong>
        </div>
      </div>
    </section>

    <section class="statistics-panel" aria-labelledby="statistics-title">
      <div class="statistics-heading">
        <div>
          <span class="eyebrow">АНАЛИТИКА</span>
          <h2 id="statistics-title">Статистика давления и пульса</h2>
          <p>Сводные показатели за выбранный период.</p>
        </div>
        <div class="statistics-period-field">
          <label for="statistics-period">Период</label>
          <select id="statistics-period" v-model="statisticsRange">
            <option v-for="option in statisticsRangeOptions" :key="option.value" :value="option.value">
              {{ option.label }}
            </option>
          </select>
        </div>
      </div>

      <div v-if="statisticsLoading" class="statistics-state" role="status" aria-live="polite">
        <div class="spinner statistics-spinner" aria-hidden="true"></div>
        <span>Загружаем статистику измерений…</span>
      </div>
      <div v-else-if="statisticsError" class="statistics-state statistics-error" role="alert">
        <p>{{ statisticsError }}</p>
        <button class="secondary-button" type="button" @click="loadStatistics">Повторить</button>
      </div>
      <div v-else-if="!statistics || statistics.measurementCount === 0" class="statistics-state statistics-empty">
        <span class="statistics-empty-icon"><DiaryIcon name="pulse" :size="25" /></span>
        <div>
          <strong>Нет измерений за выбранный период</strong>
          <p>Добавьте измерение или выберите другой период.</p>
        </div>
      </div>
      <div v-else class="statistics-grid">
        <article class="statistics-card statistics-pressure-card">
          <div class="statistics-card-heading">
            <span class="statistics-icon"><DiaryIcon name="pulse" :size="20" /></span>
            <div><strong>Среднее давление</strong><span>Верхнее / нижнее</span></div>
          </div>
          <div class="statistics-main-value">
            <strong>{{ formatStatistic(statistics.averageSystolicPressure) }} / {{ formatStatistic(statistics.averageDiastolicPressure) }}</strong>
            <span>мм рт. ст.</span>
          </div>
          <div class="statistics-ranges">
            <div><span>Систолическое</span><strong>{{ formatRange(statistics.minSystolicPressure, statistics.maxSystolicPressure) }}</strong></div>
            <div><span>Диастолическое</span><strong>{{ formatRange(statistics.minDiastolicPressure, statistics.maxDiastolicPressure) }}</strong></div>
          </div>
        </article>

        <article class="statistics-card statistics-pulse-card">
          <div class="statistics-card-heading">
            <span class="statistics-icon"><DiaryIcon name="history" :size="20" /></span>
            <div><strong>Средний пульс</strong><span>Частота сердечных сокращений</span></div>
          </div>
          <div class="statistics-main-value">
            <strong>{{ formatStatistic(statistics.averagePulse) }}</strong><span>уд/мин</span>
          </div>
          <div class="statistics-single-range">
            <span>Минимум — максимум</span>
            <strong>{{ formatRange(statistics.minPulse, statistics.maxPulse) }} уд/мин</strong>
          </div>
        </article>

        <article class="statistics-card statistics-count-card">
          <div class="statistics-card-heading">
            <span class="statistics-icon"><DiaryIcon name="calendar" :size="20" /></span>
            <div><strong>Измерения</strong><span>За выбранный период</span></div>
          </div>
          <div class="statistics-main-value statistics-count-value">
            <strong>{{ statistics.measurementCount }}</strong><span>{{ measurementCountLabel(statistics.measurementCount) }}</span>
          </div>
          <p class="statistics-count-note">Данные учитываются только для вашей учётной записи.</p>
        </article>
      </div>
    </section>

    <div class="history-toolbar">
      <div>
        <span class="eyebrow">МОИ ЗАПИСИ</span>
        <h2>История измерений</h2>
      </div>
    </div>

    <form class="vital-filters" @submit.prevent="applyFilters">
      <h3>Фильтры</h3>
      <div class="vital-filter-grid">
        <label>Дата с<input v-model="draft.fromDate" type="date" /></label>
        <label>Дата по<input v-model="draft.toDate" type="date" /></label>
        <div v-for="field in rangeFields" :key="field.min" class="vital-range">
          <span>{{ field.label }}</span>
          <div>
            <input v-model="draft[field.min]" type="number" min="1" step="1" placeholder="От" :aria-label="field.label + ' от'" />
            <input v-model="draft[field.max]" type="number" min="1" step="1" placeholder="До" :aria-label="field.label + ' до'" />
          </div>
        </div>
        <label>Положение тела
          <select v-model="draft.bodyPosition">
            <option value="">Любое</option><option value="Sitting">Сидя</option>
            <option value="Standing">Стоя</option><option value="Lying">Лёжа</option>
          </select>
        </label>
        <label>Связь с приступом
          <select v-model="draft.attackLink">
            <option value="">Все</option><option value="linked">Связанные</option>
            <option value="unlinked">Без связи</option>
          </select>
        </label>
      </div>
      <p v-if="filterError" class="feedback feedback-error" role="alert">{{ filterError }}</p>
      <div class="vital-filter-actions">
        <button type="button" class="secondary-button" @click="resetFilters">Сбросить</button>
        <button type="submit" class="primary-button">Применить фильтры</button>
      </div>
    </form>

    <div class="vital-results-toolbar">
      <div class="vital-results-count"><span>Всего измерений</span><strong>{{ totalCount }}</strong></div>
      <div class="vital-sort-field">
        <label for="vital-sort">Сортировка</label>
        <select id="vital-sort" v-model="sortOrder" @change="changeSort">
          <option v-for="option in sortOptions" :key="option.value" :value="option.value">{{ option.label }}</option>
        </select>
      </div>
      <div class="page-size-field">
        <label for="page-size">Записей на странице</label>
        <select
          id="page-size"
          v-model.number="pageSize"
          :disabled="loading"
          @change="changePageSize"
        >
          <option :value="5">5</option>
          <option :value="10">10</option>
          <option :value="20">20</option>
        </select>
      </div>
    </div>

    <div v-if="actionError" class="feedback feedback-error" role="alert">
      {{ actionError }}
    </div>

    <section v-if="loading" class="state-panel" role="status" aria-live="polite">
      <div class="spinner" aria-hidden="true"></div>
      <h3>Загружаем измерения</h3>
      <p>Получаем записи из вашего дневника здоровья.</p>
    </section>

    <section v-else-if="errorMessage" class="state-panel" role="alert">
      <span class="state-symbol"><DiaryIcon name="pulse" :size="36" /></span>
      <h3>Не удалось загрузить измерения</h3>
      <p>{{ errorMessage }}</p>
      <button class="secondary-button" type="button" @click="loadMeasurements">
        Повторить попытку
      </button>
    </section>

    <section v-else-if="measurements.length === 0" class="state-panel empty-state">
      <div class="empty-circle" aria-hidden="true">
        <div class="empty-circle-inner"><DiaryIcon name="pulse" :size="51" /></div>
      </div>
      <h3>{{ hasFilters ? 'Измерения не найдены' : 'Здесь появятся ваши измерения' }}</h3>
      <template v-if="hasFilters">
        <p>Измените параметры поиска или сбросьте фильтры.</p>
        <button type="button" class="secondary-button" @click="resetFilters">Сбросить фильтры</button>
      </template>
      <template v-else>
      <p>Запишите давление и пульс, чтобы наблюдать изменения и сравнивать самочувствие.</p>
      <button type="button" class="primary-button empty-action" @click="openCreate">
        <DiaryIcon name="plus" :size="19" />
        Первое измерение
      </button>
      </template>
    </section>

    <template v-else>
      <div class="measurements-list">
        <article
          v-for="measurement in measurements"
          :key="measurement.id"
          class="measurement-card"
        >
          <div class="card-head">
            <div class="card-title">
              <span class="date-icon" aria-hidden="true">
                <DiaryIcon name="calendar" :size="21" />
              </span>
              <div>
                <span class="card-caption">ИЗМЕРЕНИЕ</span>
                <h3>{{ formatDate(measurement.measuredAt) }}</h3>
              </div>
            </div>
            <div class="card-actions">
              <button type="button" class="edit-button" @click="openEdit(measurement.id)">
                Изменить
              </button>
              <button
                class="delete-button"
                type="button"
                :disabled="deletingId !== null || loading"
                @click="removeMeasurement(measurement.id)"
              >
                {{ deletingId === measurement.id ? 'Удаление...' : 'Удалить' }}
              </button>
            </div>
          </div>

          <div class="measurements-grid">
            <div class="metric metric-pressure">
              <span class="metric-icon"><DiaryIcon name="pulse" :size="20" /></span>
              <span class="metric-label">Артериальное давление</span>
              <div class="metric-number">
                <strong>{{ measurement.systolicPressure }}/{{ measurement.diastolicPressure }}</strong>
                <small>мм рт. ст.</small>
              </div>
              <p>Верхнее / нижнее</p>
            </div>
            <div class="metric metric-pulse">
              <span class="metric-icon"><DiaryIcon name="history" :size="20" /></span>
              <span class="metric-label">Пульс</span>
              <div class="metric-number">
                <strong>{{ measurement.pulse }}</strong>
                <small>уд/мин</small>
              </div>
              <p>Частота сердечных сокращений</p>
            </div>
          </div>

          <div class="measurement-context">
            <span class="context-chip">
              <DiaryIcon name="user" :size="16" />
              {{ bodyPositionLabel(measurement.bodyPosition) }}
            </span>
            <RouterLink
              v-if="measurement.migraineAttackId"
              :to="{
                name: 'migraine-attack-details',
                params: { id: measurement.migraineAttackId },
              }"
              class="context-chip context-link"
            >
              <DiaryIcon name="brain" :size="16" />
              Связанный приступ
              <DiaryIcon name="right" :size="14" />
            </RouterLink>
            <span v-else class="context-chip context-muted">Без связи с приступом</span>
          </div>

          <div v-if="measurement.notes" class="notes">
            <strong>Заметки</strong>
            <p>{{ measurement.notes }}</p>
          </div>
        </article>
      </div>

      <nav v-if="totalPages > 1" class="pagination" aria-label="Страницы истории измерений">
        <button
          type="button"
          class="secondary-button"
          :disabled="currentPage === 1 || loading"
          @click="changePage(currentPage - 1)"
        >
          <DiaryIcon name="left" :size="16" /> Назад
        </button>
        <span>Страница {{ currentPage }} из {{ totalPages }}</span>
        <button
          type="button"
          class="secondary-button"
          :disabled="currentPage === totalPages || loading"
          @click="changePage(currentPage + 1)"
        >
          Вперёд <DiaryIcon name="right" :size="16" />
        </button>
      </nav>
    </template>
  </div>
  <VitalMeasurementDialog
    ref="measurementDialog"
    :mode="modalMode"
    :measurement-id="modalMeasurementId"
    :initial-attack-id="modalAttackId"
    @saved="onDialogSaved"
    @closed="onDialogClosed"
  />
</template>

<style scoped>
.vitals-page {
  width: 100%;
  color: var(--md-dark, #30223f);
}

.vitals-hero {
  position: relative;
  display: flex;
  justify-content: space-between;
  align-items: center;
  min-height: 258px;
  gap: 24px;
  padding: clamp(24px, 4vw, 46px);
  overflow: hidden;
  border: 1px solid #e8d9f3;
  border-radius: 28px;
  background: linear-gradient(115deg, #f3e7fb 0%, #fbf7fe 65%, #f9f0fe 100%);
  box-shadow: 0 9px 28px #5a37840b;
}

.hero-copy { position: relative; z-index: 1; max-width: 650px; }
.eyebrow {
  color: var(--md-primary, #7950b5);
  font-size: 11px;
  font-weight: 800;
  letter-spacing: 1.5px;
}
.vitals-hero h1 {
  margin: 14px 0 10px;
  font-size: clamp(31px, 4.1vw, 46px);
  font-weight: 800;
  letter-spacing: -1.5px;
  line-height: 1.12;
}
.vitals-hero p {
  max-width: 510px;
  margin: 0 0 25px;
  color: var(--md-muted, #71647e);
  font-size: 15px;
  line-height: 1.65;
}
.primary-button {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  gap: 10px;
  min-height: 47px;
  padding: 11px 22px;
  border: 0;
  border-radius: 16px;
  background: linear-gradient(110deg, #a272d0, #794ab2);
  color: #fff !important;
  font-size: 14px;
  font-weight: 750;
  text-decoration: none;
  box-shadow: 0 6px 16px #8050b128;
  transition: filter 0.18s ease, transform 0.18s ease;
}
.primary-button:hover { filter: brightness(1.05); transform: translateY(-1px); }
.hero-visual {
  position: relative;
  display: grid;
  place-items: center;
  flex: 0 0 190px;
  width: 190px;
  height: 190px;
}
.hero-orbit {
  position: absolute;
  border: 2px solid #cfa9e7;
  border-radius: 50%;
}
.hero-orbit-outer { inset: 3px; opacity: 0.45; }
.hero-orbit-inner { inset: 21px; opacity: 0.6; border-style: dashed; }
.hero-symbol {
  display: grid;
  place-items: center;
  width: 109px;
  height: 109px;
  border-radius: 50%;
  background: #fff9;
  color: #8656bb;
  box-shadow: 0 7px 25px #8050b11c;
}

.overview {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 16px;
  margin: 22px 0 34px;
}
.overview-card {
  display: flex;
  align-items: center;
  gap: 17px;
  min-width: 0;
  padding: 23px;
  border: 1px solid var(--md-border, #e7ddef);
  border-radius: 22px;
  background: var(--md-card, #fffdfd);
  box-shadow: 0 6px 21px #5a378409;
}
.overview-icon {
  display: grid;
  flex: 0 0 45px;
  place-items: center;
  width: 45px;
  height: 45px;
  border-radius: 15px;
  background: #f2e7fa;
  color: #8857bd;
}
.overview-card p { margin: 0 0 2px; color: var(--md-muted, #71647e); font-size: 12px; }
.overview-card strong { display: block; font-size: 28px; line-height: 1.2; }

.statistics-panel {
  margin: 0 0 34px;
  padding: clamp(20px, 3vw, 28px);
  border: 1px solid var(--md-border, #e7ddef);
  border-radius: 24px;
  background: linear-gradient(145deg, #fffdfd 0%, #fbf7fe 100%);
  box-shadow: 0 7px 24px #5a378409;
}
.statistics-heading {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 18px;
  margin-bottom: 20px;
}
.statistics-heading h2 {
  margin: 5px 0 4px;
  font-size: clamp(19px, 2.4vw, 24px);
  letter-spacing: -0.5px;
}
.statistics-heading p {
  margin: 0;
  color: var(--md-muted, #71647e);
  font-size: 13px;
  line-height: 1.5;
}
.statistics-period-field {
  display: flex;
  align-items: center;
  gap: 10px;
  flex: 0 0 auto;
}
.statistics-period-field label { color: var(--md-muted, #71647e); font-size: 13px; }
.statistics-period-field select {
  min-width: 126px;
  padding: 10px 12px;
  border: 1px solid #e2d4eb;
  border-radius: 13px;
  background: #fff;
  color: var(--md-dark, #30223f);
  font: inherit;
  font-size: 13px;
}
.statistics-grid {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 13px;
}
.statistics-card {
  min-width: 0;
  padding: 19px;
  border: 1px solid #eadcf2;
  border-radius: 19px;
  background: #fff;
}
.statistics-card-heading { display: flex; align-items: center; gap: 11px; min-height: 43px; }
.statistics-icon {
  display: grid;
  flex: 0 0 40px;
  place-items: center;
  width: 40px;
  height: 40px;
  border-radius: 13px;
  background: #f2e7fa;
  color: #8857bd;
}
.statistics-card-heading > div { display: grid; gap: 3px; min-width: 0; }
.statistics-card-heading strong { color: var(--md-dark, #30223f); font-size: 13px; font-weight: 750; }
.statistics-card-heading > div > span { color: var(--md-muted, #71647e); font-size: 11px; line-height: 1.35; }
.statistics-main-value { display: flex; align-items: baseline; flex-wrap: wrap; gap: 8px; margin: 20px 0 16px; }
.statistics-main-value > strong {
  color: var(--md-dark, #30223f);
  font-size: clamp(25px, 2.8vw, 34px);
  font-weight: 800;
  letter-spacing: -0.8px;
  line-height: 1.15;
  overflow-wrap: anywhere;
}
.statistics-main-value > span { color: #806b90; font-size: 11px; }
.statistics-ranges { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 10px; padding-top: 13px; border-top: 1px solid #f0e8f4; }
.statistics-ranges > div, .statistics-single-range { display: grid; gap: 5px; min-width: 0; }
.statistics-ranges span, .statistics-single-range > span { color: var(--md-muted, #71647e); font-size: 10px; line-height: 1.35; }
.statistics-ranges strong, .statistics-single-range strong { color: #7950a6; font-size: 14px; font-weight: 750; overflow-wrap: anywhere; }
.statistics-single-range { padding-top: 13px; border-top: 1px solid #f0e8f4; }
.statistics-count-value { margin-bottom: 11px; }
.statistics-count-note { margin: 0; color: var(--md-muted, #71647e); font-size: 11px; line-height: 1.5; }
.statistics-state {
  display: flex;
  align-items: center;
  justify-content: center;
  flex-wrap: wrap;
  gap: 12px;
  min-height: 112px;
  padding: 20px;
  border: 1px dashed #e6d8ee;
  border-radius: 17px;
  background: #fff9;
  color: var(--md-muted, #71647e);
  font-size: 13px;
  text-align: center;
}
.statistics-spinner { width: 25px; height: 25px; border-width: 3px; }
.statistics-error { flex-direction: column; color: #a53d63; }
.statistics-error p { margin: 0; }
.statistics-empty { justify-content: flex-start; text-align: left; }
.statistics-empty-icon {
  display: grid;
  flex: 0 0 43px;
  place-items: center;
  width: 43px;
  height: 43px;
  border-radius: 14px;
  background: #f2e7fa;
  color: #8857bd;
}
.statistics-empty strong { color: var(--md-dark, #30223f); font-size: 13px; }
.statistics-empty p { margin: 4px 0 0; color: var(--md-muted, #71647e); font-size: 12px; }
.history-toolbar {
  display: flex;
  justify-content: space-between;
  align-items: end;
  gap: 20px;
  margin-bottom: 18px;
}
.history-toolbar h2 { margin: 5px 0 0; font-size: 24px; letter-spacing: -0.5px; }
.page-size-field { display: flex; align-items: center; gap: 11px; }
.page-size-field label { color: var(--md-muted, #71647e); font-size: 13px; }
.page-size-field select {
  width: 78px;
  padding: 10px 12px;
  border: 1px solid #e2d4eb;
  border-radius: 13px;
  background: #fff;
  color: var(--md-dark, #30223f);
}

.measurements-list { display: grid; gap: 16px; }
.measurement-card {
  padding: clamp(20px, 3vw, 28px);
  border: 1px solid var(--md-border, #e7ddef);
  border-radius: 24px;
  background: var(--md-card, #fffdfd);
  box-shadow: 0 7px 24px #5a378409;
}
.card-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  margin-bottom: 22px;
}
.card-title { display: flex; align-items: center; gap: 13px; min-width: 0; }
.date-icon {
  display: grid;
  flex: 0 0 45px;
  place-items: center;
  width: 45px;
  height: 45px;
  border-radius: 15px;
  background: #f2e8fb;
  color: #8151b4;
}
.card-caption { color: #9a7eaf; font-size: 11px; font-weight: 800; letter-spacing: 1px; }
.card-title h3 { margin: 3px 0 0; font-size: clamp(16px, 2.2vw, 20px); font-weight: 750; }
.card-actions { display: flex; flex-wrap: wrap; align-items: center; gap: 9px; }
.edit-button, .delete-button {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-height: 39px;
  padding: 8px 14px;
  border-radius: 12px;
  font-size: 13px;
  font-weight: 700;
  text-decoration: none;
  white-space: nowrap;
}
.edit-button { border: 1px solid #e4d3ee; background: #f4eafc; color: #7848b1 !important; }
.edit-button:hover { background: #eddef8; }
.delete-button { border: 1px solid #f1d8dd; background: #fff7f9; color: #b34a69; }
.delete-button:hover:not(:disabled) { background: #ffeef3; }

.measurements-grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 13px; }
.metric {
  position: relative;
  min-width: 0;
  padding: 20px;
  border: 1px solid #efdef8;
  border-radius: 19px;
  background: linear-gradient(145deg, #f8f0fd, #fcf9fe);
}
.metric-pulse { border-color: #ede3f5; background: linear-gradient(145deg, #f6f1fb, #fdfafe); }
.metric-icon { display: inline-flex; margin-bottom: 8px; color: #8958bd; }
.metric-label { display: block; color: var(--md-muted, #71647e); font-size: 13px; font-weight: 600; }
.metric-number { display: flex; align-items: baseline; flex-wrap: wrap; gap: 9px; margin-top: 8px; }
.metric-number strong { font-size: clamp(26px, 3vw, 34px); font-weight: 800; letter-spacing: -0.6px; }
.metric-number small { color: #806b90; font-size: 12px; }
.metric p { margin: 5px 0 0; color: #907b9d; font-size: 12px; }

.measurement-context { display: flex; align-items: center; flex-wrap: wrap; gap: 9px; margin-top: 17px; }
.context-chip {
  display: inline-flex;
  align-items: center;
  gap: 7px;
  min-height: 31px;
  padding: 6px 11px;
  border: 1px solid #e9d8f3;
  border-radius: 20px;
  background: #faf4fd;
  color: #785b8d;
  font-size: 12px;
  font-weight: 600;
}
.context-link { color: #7848b1 !important; text-decoration: none; }
.context-link:hover { background: #f0e2f9; }
.context-muted { border-color: #eee8f0; background: #faf8fb; color: #998a9e; }
.notes { margin-top: 17px; padding: 16px 18px; border-radius: 15px; background: #f8f4fa; }
.notes strong { color: #746086; font-size: 12px; }
.notes p { margin: 6px 0 0; color: #5a4a69; font-size: 13px; line-height: 1.65; overflow-wrap: anywhere; white-space: pre-wrap; }

.state-panel {
  display: flex;
  flex-direction: column;
  align-items: center;
  min-height: 325px;
  padding: 44px 24px;
  border: 1px solid var(--md-border, #e7ddef);
  border-radius: 26px;
  background: #fffdfd;
  text-align: center;
  box-shadow: 0 6px 25px #5a378408;
}
.state-panel h3 { margin: 17px 0 6px; font-size: clamp(19px, 2.3vw, 24px); }
.state-panel p { max-width: 440px; margin: 5px 0 18px; color: var(--md-muted, #71647e); font-size: 14px; line-height: 1.65; }
.state-symbol { color: #8454b8; }
.empty-state { min-height: 375px; justify-content: center; }
.empty-circle {
  display: grid;
  place-items: center;
  width: 138px;
  height: 138px;
  border: 10px solid #e8d4f5;
  border-top-color: #b68bdf;
  border-radius: 50%;
  background: #faf5fd;
}
.empty-circle-inner { display: grid; place-items: center; color: #8454b8; }
.empty-action { margin-top: 5px; }
.feedback-error { margin-bottom: 16px; padding: 14px 18px; border: 1px solid #f0cad8; border-radius: 15px; background: #fff2f7; color: #a53d63; }
.spinner { width: 38px; height: 38px; border: 4px solid #ecddf4; border-top-color: #8857bd; border-radius: 50%; animation: spin 0.9s linear infinite; }
@keyframes spin { to { transform: rotate(360deg); } }
.secondary-button {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  min-height: 40px;
  padding: 9px 15px;
  border: 1px solid #decbeb;
  border-radius: 13px;
  background: #fff;
  color: #7950b5;
  font-size: 13px;
  font-weight: 700;
}
.secondary-button:hover:not(:disabled) { background: #f4eafa; }
.pagination { display: flex; align-items: center; justify-content: center; flex-wrap: wrap; gap: 14px; margin-top: 24px; }
.pagination span { color: var(--md-muted, #71647e); font-size: 13px; }

@media (max-width: 1050px) {
  .overview { grid-template-columns: repeat(2, minmax(0, 1fr)); }
  .overview-card:last-child { grid-column: 1 / -1; }
  .statistics-grid { grid-template-columns: repeat(2, minmax(0, 1fr)); }
  .statistics-count-card { grid-column: 1 / -1; }
}
@media (max-width: 720px) {
  .vitals-hero { padding: 26px 22px; min-height: auto; }
  .statistics-heading { align-items: stretch; flex-direction: column; }
  .statistics-period-field { justify-content: space-between; }
  .statistics-period-field select { flex: 1; }
  .statistics-grid { grid-template-columns: 1fr; }
  .statistics-count-card { grid-column: auto; }
  .statistics-card { padding: 17px; }
  .hero-visual { display: none; }
  .vitals-hero h1 { letter-spacing: -0.9px; }
  .overview { grid-template-columns: 1fr; gap: 10px; margin-bottom: 28px; }
  .overview-card:last-child { grid-column: auto; }
  .overview-card { padding: 16px 18px; }
  .history-toolbar { align-items: start; }
  .measurements-grid { grid-template-columns: 1fr; }
  .card-head { align-items: stretch; flex-direction: column; }
  .card-actions { margin-left: 0; }
  .card-actions > * { flex: 1; }
  .metric { padding: 17px; }
  .empty-circle { width: 110px; height: 110px; }
  .state-panel { min-height: 320px; }
}
@media (prefers-reduced-motion: reduce) {
  .primary-button { transition: none; }
  .primary-button:hover { transform: none; }
  .spinner { animation: none; }
}
 .vital-filters { padding: 22px; margin-bottom: 18px; border: 1px solid var(--md-border, #e7ddef); border-radius: 22px; background: var(--md-card, #fffdfd); }
.vital-filters h3 { margin: 0 0 16px; font-size: 18px; }
.vital-filter-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 190px), 1fr)); gap: 14px; }
.vital-filter-grid label, .vital-range { display: grid; align-content: start; gap: 6px; min-width: 0; font-size: 13px; color: var(--md-muted, #71647e); }
.vital-range > div { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 8px; }
.vital-filter-grid input, .vital-filter-grid select { box-sizing: border-box; width: 100%; min-width: 0; min-height: 40px; padding: 8px 10px; border: 1px solid #e2d4eb; border-radius: 12px; background: #fff; color: var(--md-dark, #30223f); font: inherit; }
.vital-filter-actions { display: flex; flex-wrap: wrap; gap: 12px; justify-content: flex-end; margin-top: 24px; }
.vital-filters .feedback { margin-top: 14px; }

.vital-filter-actions button { min-height: 46px; border-radius: 999px; padding: 10px 20px; }
.vital-results-toolbar { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 16px; margin-bottom: 20px; }
.vital-results-count { display: flex; align-items: center; gap: 14px; padding: 12px 19px; border: 1px solid var(--md-border, #e7ddef); border-radius: 17px; background: var(--md-card, #fffdfd); color: var(--md-muted, #71647e); font-size: 13px; }
.vital-results-count strong { color: var(--md-primary, #7950b5); font-size: 24px; }
.vital-sort-field { display: flex; align-items: center; gap: 11px; }
.vital-sort-field label, .vital-results-toolbar .page-size-field label { font-size: 13px; font-weight: 700; color: var(--md-muted, #71647e); }
.vital-sort-field select, .vital-results-toolbar .page-size-field select { min-height: 46px; padding: 10px 16px; border: 1px solid var(--md-border, #e7ddef); border-radius: 14px; background: var(--md-card, #fffdfd); color: var(--md-dark, #30223f); font: inherit; }
.vital-sort-field select { width: clamp(180px, 24vw, 300px); }
@media (max-width: 720px) { .vital-results-toolbar { align-items: stretch; flex-direction: column; } .vital-sort-field, .vital-results-toolbar .page-size-field { justify-content: space-between; } .vital-sort-field select { width: auto; flex: 1; min-width: 0; } }
</style>
