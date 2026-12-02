<script setup lang="ts">
import { getSymptomLabel, getTriggerLabel } from '@/utils/referenceLabels'
import { nextTick, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'

import { getMigraineAttackById, deleteMigraineAttack } from '@/api/migraineAttacks'

import type {
  MigraineAttack,
  PainLocation,
  MedicationEffectiveness,
} from '@/types/migraineAttack'
import type { BodyPosition } from '@/types/vitalMeasurement'
import DiaryIcon from '@/components/diary/DiaryIcon.vue'
import PainLocationIcon from '@/components/diary/PainLocationIcon.vue'
import MigraineAttackDialog from '@/components/diary/MigraineAttackDialog.vue'

const route = useRoute()
const router = useRouter()

const attack = ref<MigraineAttack | null>(null)

const loading = ref(true)
const errorMessage = ref('')

const deleting = ref(false)
const deleteError = ref('')
const editDialog = ref<InstanceType<typeof MigraineAttackDialog> | null>(null)

const painLocations: Record<PainLocation, string> = {
  LeftSide: 'Левая сторона головы',
  RightSide: 'Правая сторона головы',
  BothSides: 'Обе стороны головы',
  Forehead: 'Лоб',
  Temples: 'Виски',
  Occiput: 'Затылок',
  Other: 'Другое',
}

function bodyPositionLabel(position: BodyPosition | null): string {
  if (position === 'Sitting') return 'сидя'
  if (position === 'Standing') return 'стоя'
  if (position === 'Lying') return 'лёжа'
  return 'положение тела не указано'
}

function medicationEffectivenessLabel(value: MedicationEffectiveness): string {
  const labels: Record<MedicationEffectiveness, string> = {
    NotAssessed: 'Не оценено',
    Helped: 'Помог',
    PartiallyHelped: 'Помог частично',
    DidNotHelp: 'Не помог',
  }
  return labels[value]
}

function getIntensityLabel(intensity: number): string {
  if (intensity <= 3) return 'Слабая боль'
  if (intensity <= 6) return 'Умеренная боль'
  return 'Сильная боль'
}

function parseDateOnly(value: string | null | undefined): Date | null {
  if (!value) {
    return null
  }

  // DateOnly приходит из API в формате YYYY-MM-DD.
  // Создаём локальную дату, чтобы часовой пояс не сдвигал календарный день.
  const dateOnlyMatch = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value)

  if (dateOnlyMatch) {
    const year = Number(dateOnlyMatch[1])
    const month = Number(dateOnlyMatch[2])
    const day = Number(dateOnlyMatch[3])
    const date = new Date(year, month - 1, day)

    if (date.getFullYear() !== year || date.getMonth() !== month - 1 || date.getDate() !== day) {
      return null
    }

    return date
  }

  const parsedDate = new Date(value)
  return Number.isNaN(parsedDate.getTime()) ? null : parsedDate
}

function formatDateOnly(value: string | null | undefined): string {
  const date = parseDateOnly(value)

  if (!date) {
    return 'Дата не указана'
  }

  return new Intl.DateTimeFormat('ru-RU', {
    day: '2-digit',
    month: 'long',
    year: 'numeric',
  }).format(date)
}

function formatDateTime(value: string | null | undefined): string {
  if (!value) {
    return 'Время не указано'
  }

  const date = new Date(value)

  if (Number.isNaN(date.getTime())) {
    return 'Время не указано'
  }

  return new Intl.DateTimeFormat('ru-RU', {
    day: '2-digit',
    month: 'long',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  }).format(date)
}

function formatTimeOnly(value: string | null | undefined): string {
  if (!value) {
    return 'Время не указано'
  }

  const date = new Date(value)
  if (Number.isNaN(date.getTime())) {
    return 'Время не указано'
  }

  return new Intl.DateTimeFormat('ru-RU', {
    hour: '2-digit',
    minute: '2-digit',
  }).format(date)
}

function formatAttackMoment(
  dateValue: string | null | undefined,
  dateTimeValue: string | null | undefined,
): string {
  if (dateTimeValue) {
    return formatDateTime(dateTimeValue)
  }

  if (dateValue) {
    return `${formatDateOnly(dateValue)} · Время не указано`
  }

  return 'Время не указано'
}

function formatAttackDateRange(
  startDate: string | null | undefined,
  endDate: string | null | undefined,
  startAt: string | null | undefined,
): string {
  // Для приступов с известным временем сохраняем прежнее отображение даты и времени.
  if (startAt) {
    return formatDateTime(startAt)
  }

  if (startDate && endDate) {
    const formattedStartDate = formatDateOnly(startDate)
    const formattedEndDate = formatDateOnly(endDate)

    return startDate === endDate
      ? formattedStartDate
      : `${formattedStartDate} — ${formattedEndDate}`
  }

  if (startDate) {
    return formatDateOnly(startDate)
  }

  return 'Дата не указана'
}

function formatDuration(minutes: number | null | undefined): string {
  if (minutes === null || minutes === undefined || !Number.isFinite(minutes)) {
    return 'Не рассчитана'
  }

  const rounded = Math.round(minutes)

  if (rounded < 60) {
    return `${rounded} мин`
  }

  const hours = Math.floor(rounded / 60)
  const remainingMinutes = rounded % 60

  return remainingMinutes ? `${hours} ч ${remainingMinutes} мин` : `${hours} ч`
}

function getIntensityClass(intensity: number): string {
  if (intensity <= 3) {
    return 'intensity-low'
  }

  if (intensity <= 6) {
    return 'intensity-medium'
  }

  return 'intensity-high'
}

let latestRequestId = 0

async function loadAttack() {
  const requestId = ++latestRequestId
  const id = route.params.id

  loading.value = true
  errorMessage.value = ''
  deleteError.value = ''
  attack.value = null

  if (typeof id !== 'string' || !id) {
    errorMessage.value = 'Некорректный идентификатор приступа.'
    loading.value = false
    return
  }

  try {
    const result = await getMigraineAttackById(id)

    if (requestId !== latestRequestId) {
      return
    }

    attack.value = result
  } catch (error) {
    if (requestId !== latestRequestId) {
      return
    }

    errorMessage.value =
      error instanceof Error ? error.message : 'Не удалось загрузить информацию о приступе.'
  } finally {
    if (requestId === latestRequestId) {
      loading.value = false
    }
  }
}

async function openEdit() {
  await editDialog.value?.open()
}
async function onEditSaved() {
  onEditClosed()
  await loadAttack()
}
function onEditClosed() {
  // Ссылки старого формата /edit перенаправляются сюда с ?edit=1.
  if (route.query.edit === '1') {
    const otherQuery = { ...route.query }
    delete otherQuery.edit
    void router.replace({
      name: 'migraine-attack-details',
      params: { id: route.params.id },
      query: otherQuery,
    })
  }
}
watch(
  () => [attack.value?.id, route.query.edit] as const,
  async ([id, requested]) => {
    if (id && requested === '1') {
      await nextTick()
      if (!editDialog.value?.isOpen()) await editDialog.value?.open()
    }
  },
  { flush: 'post' },
)

async function confirmDelete() {
  const currentAttack = attack.value

  if (!currentAttack || deleting.value || loading.value) {
    return
  }

  const confirmed = window.confirm(
    'Вы действительно хотите удалить запись о приступе мигрени?\n\nЭто действие нельзя отменить.',
  )

  if (!confirmed) {
    return
  }

  deleting.value = true
  deleteError.value = ''

  try {
    await deleteMigraineAttack(currentAttack.id)
  } catch (error) {
    deleteError.value = error instanceof Error ? error.message : 'Не удалось удалить приступ.'

    deleting.value = false
    return
  }

  deleting.value = false

  await router.push({
    name: 'migraine-attacks',
  })
}

watch(
  () => route.params.id,
  () => void loadAttack(),
  { immediate: true },
)
</script>

<template>
  <div class="details-page">
    <div class="details-topbar">
      <RouterLink to="/migraine-attacks" class="back-link">
        <DiaryIcon name="left" :size="17" />
        <span>К истории приступов</span>
      </RouterLink>
      <span class="record-caption">Личный дневник здоровья</span>
    </div>

    <!-- Состояние загрузки -->
    <div v-if="loading" class="state-card" role="status" aria-live="polite">
      <div class="spinner" aria-hidden="true"></div>
      <h2>Загружаем запись</h2>
      <p>Получаем информацию о приступе из дневника...</p>
    </div>

    <!-- Ошибка загрузки -->
    <div v-else-if="errorMessage" class="state-card error-state" role="alert">
      <div class="state-icon" aria-hidden="true">!</div>
      <h2>Не удалось открыть запись</h2>
      <p>{{ errorMessage }}</p>
      <button type="button" class="button button-secondary" @click="loadAttack">
        Повторить попытку
      </button>
    </div>

    <template v-else-if="attack">
      <!-- Главная карточка -->
      <header class="hero-card">
        <div class="hero-mark" aria-hidden="true">
          <DiaryIcon name="brain" :size="38" />
        </div>

        <div class="hero-copy">
          <p class="eyebrow">ДНЕВНИК ЗДОРОВЬЯ</p>
          <h1>Приступ мигрени</h1>
          <p class="hero-date">
            <DiaryIcon name="calendar" :size="17" />
            <span>{{
              formatAttackDateRange(attack.startDate, attack.endDate, attack.startAt)
            }}</span>
          </p>
        </div>

        <div class="intensity-card" :class="getIntensityClass(attack.intensity)">
          <div class="intensity-heading">
            <span>Интенсивность боли</span>
            <strong>{{ attack.intensity }}<small>/10</small></strong>
          </div>
          <div
            class="intensity-track"
            role="progressbar"
            :aria-valuenow="attack.intensity"
            aria-valuemin="1"
            aria-valuemax="10"
            :aria-label="`Интенсивность боли: ${attack.intensity} из 10`"
          >
            <span :style="{ width: `${attack.intensity * 10}%` }"></span>
          </div>
          <p>{{ getIntensityLabel(attack.intensity) }}</p>
        </div>
      </header>

      <!-- Основные параметры -->
      <section class="content-card">
        <div class="section-heading">
          <span class="section-icon" aria-hidden="true">
            <DiaryIcon name="calendar" :size="21" />
          </span>
          <div>
            <h2>Основная информация</h2>
            <p>Время, продолжительность и локализация боли</p>
          </div>
        </div>

        <div class="metrics-grid">
          <article class="metric-card">
            <span class="metric-icon" aria-hidden="true">
              <DiaryIcon name="clock" :size="19" />
            </span>
            <div class="metric-copy">
              <span class="metric-label">Начало приступа</span>
              <strong>{{ formatAttackMoment(attack.startDate, attack.startAt) }}</strong>
            </div>
          </article>

          <article class="metric-card">
            <span class="metric-icon" aria-hidden="true">
              <DiaryIcon name="clock" :size="19" />
            </span>
            <div class="metric-copy">
              <span class="metric-label">Окончание приступа</span>
              <strong>{{ formatAttackMoment(attack.endDate, attack.endAt) }}</strong>
            </div>
          </article>

          <article class="metric-card">
            <span class="metric-icon" aria-hidden="true">
              <DiaryIcon name="history" :size="19" />
            </span>
            <div class="metric-copy">
              <span class="metric-label">Продолжительность</span>
              <strong>{{ formatDuration(attack.durationMinutes) }}</strong>
            </div>
          </article>

          <article class="metric-card">
            <span class="metric-icon location-icon" aria-hidden="true">
              <PainLocationIcon :location="attack.painLocation" />
            </span>
            <div class="metric-copy">
              <span class="metric-label">Локализация боли</span>
              <strong>{{ painLocations[attack.painLocation] ?? attack.painLocation }}</strong>
            </div>
          </article>
        </div>
      </section>

      <!-- Описание боли и заметки -->
      <section v-if="attack.painLocationDescription || attack.notes" class="content-card">
        <div class="section-heading">
          <span class="section-icon" aria-hidden="true">
            <DiaryIcon name="history" :size="21" />
          </span>
          <div>
            <h2>Описание приступа</h2>
            <p>Дополнительные наблюдения о самочувствии</p>
          </div>
        </div>

        <div class="description-grid">
          <article v-if="attack.painLocationDescription" class="description-block">
            <span class="description-label">Характер боли</span>
            <p>{{ attack.painLocationDescription }}</p>
          </article>

          <article v-if="attack.notes" class="description-block">
            <span class="description-label">Заметки</span>
            <p>{{ attack.notes }}</p>
          </article>
        </div>
      </section>

      <!-- Симптомы, триггеры и препараты -->
      <section
        v-if="attack.symptoms.length || attack.triggers.length || attack.medications.length"
        class="content-card"
      >
        <div class="section-heading">
          <span class="section-icon" aria-hidden="true">
            <DiaryIcon name="brain" :size="21" />
          </span>
          <div>
            <h2>Дополнительные сведения</h2>
            <p>Что сопровождало приступ и какие препараты принимались</p>
          </div>
        </div>

        <div class="related-grid">
          <article v-if="attack.symptoms.length" class="related-card">
            <div class="related-heading">
              <span class="related-symbol" aria-hidden="true">
                <DiaryIcon name="brain" :size="18" />
              </span>
              <h3>Симптомы</h3>
              <span class="related-count">{{ attack.symptoms.length }}</span>
            </div>

            <div class="related-list">
              <div v-for="item in attack.symptoms" :key="item.symptomId" class="related-item">
                <span class="item-dot" aria-hidden="true"></span>
                <div>
                  <strong>{{ getSymptomLabel(item.name) }}</strong>
                  <p v-if="item.description">{{ item.description }}</p>
                </div>
              </div>
            </div>
          </article>

          <article v-if="attack.triggers.length" class="related-card">
            <div class="related-heading">
              <span class="related-symbol" aria-hidden="true">
                <DiaryIcon name="history" :size="18" />
              </span>
              <h3>Триггеры</h3>
              <span class="related-count">{{ attack.triggers.length }}</span>
            </div>

            <div class="related-list">
              <div v-for="item in attack.triggers" :key="item.triggerId" class="related-item">
                <span class="item-dot" aria-hidden="true"></span>
                <div>
                  <strong>{{ getTriggerLabel(item.name) }}</strong>
                  <p v-if="item.description">{{ item.description }}</p>
                </div>
              </div>
            </div>
          </article>

          <article v-if="attack.medications.length" class="related-card">
            <div class="related-heading">
              <span class="related-symbol" aria-hidden="true">
                <DiaryIcon name="clock" :size="18" />
              </span>
              <h3>Препараты</h3>
              <span class="related-count">{{ attack.medications.length }}</span>
            </div>

            <div class="related-list">
              <div
                v-for="item in attack.medications"
                :key="item.id"
                class="related-item medication-item"
              >
                <span class="item-dot" aria-hidden="true"></span>
                <div>
                  <strong>{{ item.name }}</strong>
                  <p v-if="item.dosage">Дозировка: {{ item.dosage }}</p>
                  <p>Дата приёма: {{ formatDateOnly(item.takenDate) }}</p>
                  <p>Время приёма: {{ formatTimeOnly(item.takenAt) }}</p>
                  <p>Эффективность: {{ medicationEffectivenessLabel(item.effectiveness) }}</p>
                </div>
              </div>
            </div>
          </article>
        </div>
      </section>

      <!-- Связанные с приступом измерения давления и пульса -->
      <section v-if="attack.vitalMeasurements !== null" class="content-card">
        <div class="section-heading">
          <span class="section-icon" aria-hidden="true">
            <DiaryIcon name="pulse" :size="21" />
          </span>
          <div>
            <h2>Давление и пульс</h2>
            <p>Измерения, привязанные к этому приступу</p>
          </div>
        </div>
        <div v-if="attack.vitalMeasurements.length" class="linked-measurements">
          <article
            v-for="measurement in attack.vitalMeasurements"
            :key="measurement.id"
            class="linked-measurement"
          >
            <div>
              <strong>{{ measurement.systolicPressure }}/{{ measurement.diastolicPressure }} мм рт. ст. · {{ measurement.pulse }} уд/мин</strong>
              <p>{{ formatDateTime(measurement.measuredAt) }} · {{ bodyPositionLabel(measurement.bodyPosition) }}</p>
            </div>
            <RouterLink :to="{ name: 'vital-measurement-edit', params: { id: measurement.id } }" class="linked-measurement-action">
              Изменить
            </RouterLink>
          </article>
        </div>
        <p v-else class="linked-measurements-empty">С этим приступом пока не связано ни одного измерения.</p>
        <RouterLink
          :to="{ name: 'vital-measurement-create', query: { migraineAttackId: attack.id } }"
          class="add-linked-measurement"
        >
          + Добавить измерение к приступу
        </RouterLink>
      </section>

      <!-- Действия -->
      <section class="record-actions" aria-label="Действия с записью">
        <div class="action-copy">
          <strong>Управление записью</strong>
          <span>Вы можете изменить данные или удалить эту запись.</span>
        </div>

        <div class="action-buttons">
          <button
            type="button"
            class="button button-primary"
            :disabled="deleting"
            @click="openEdit"
          >
            Редактировать приступ
          </button>

          <button
            type="button"
            class="button button-danger"
            :disabled="deleting"
            @click="confirmDelete"
          >
            {{ deleting ? 'Удаление...' : 'Удалить приступ' }}
          </button>
        </div>
      </section>

      <!-- Ошибка удаления -->
      <div v-if="deleteError" class="delete-error" role="alert">
        <strong>Не удалось удалить запись</strong>
        <p>{{ deleteError }}</p>
      </div>

      <footer class="details-footer">
        <p class="created-at">
          <DiaryIcon name="clock" :size="15" />
          <span>Запись создана: {{ formatDateTime(attack.createdAt) }}</span>
        </p>
        <RouterLink to="/migraine-attacks" class="footer-link">
          Вернуться к истории
          <DiaryIcon name="right" :size="16" />
        </RouterLink>
      </footer>
      <MigraineAttackDialog
        ref="editDialog"
        mode="edit"
        :attack="attack"
        @saved="onEditSaved"
        @closed="onEditClosed"
      />
    </template>
  </div>
</template>

<style scoped>
.linked-measurements { display: grid; gap: 12px; }
.linked-measurement { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 16px; padding: 17px 20px; border: 1px solid #eadcf4; border-radius: 14px; background: #fcf9fe; }
.linked-measurement strong { font-size: 15px; color: #352445; }
.linked-measurement p, .linked-measurements-empty { margin: 8px 0 0; color: #796a88; font-size: 13px; line-height: 1.5; }
.linked-measurement-action { color: #7043a7; font-size: 13px; font-weight: 700; text-decoration: none; }
.linked-measurement-action:hover { text-decoration: underline; }
.add-linked-measurement { display: inline-flex; align-items: center; margin-top: 18px; padding: 11px 16px; border: 1px solid #ddc6ed; border-radius: 12px; color: #7043a7; background: #f8f1fd; text-decoration: none; font-weight: 700; }
.add-linked-measurement:hover { background: #efe2f8; }
.add-linked-measurement:focus-visible, .linked-measurement-action:focus-visible { outline: 2px solid #7043a7; outline-offset: 3px; }

.details-page {
  width: 100%;
  max-width: 1100px;
  margin: 0 auto;
  color: var(--md-dark, #352445);
}

.details-topbar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  margin-bottom: 20px;
}

.back-link,
.footer-link {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  color: var(--md-primary, #8051b7);
  font-size: 13px;
  font-weight: 700;
  text-decoration: none;
  transition:
    color 0.18s ease,
    background 0.18s ease;
}

.back-link {
  min-height: 40px;
  padding: 8px 13px;
  border: 1px solid var(--md-border, #e6d9ef);
  border-radius: 999px;
  background: var(--md-card, #fff);
}

.back-link:hover,
.footer-link:hover {
  color: #633397;
}

.back-link:hover {
  background: var(--md-soft, #f3e7fb);
}

.record-caption {
  color: var(--md-muted, #796a88);
  font-size: 12px;
  font-weight: 600;
  letter-spacing: 0.2px;
}

.hero-card {
  position: relative;
  display: grid;
  grid-template-columns: auto minmax(0, 1fr) minmax(210px, 245px);
  align-items: center;
  gap: 22px;
  margin-bottom: 20px;
  padding: clamp(22px, 3vw, 34px);
  overflow: hidden;
  border: 1px solid var(--md-border, #e6d9ef);
  border-radius: 26px;
  background: linear-gradient(135deg, #f3e7fb 0%, #fffdfd 64%, #f8f0fc 100%);
  box-shadow: 0 5px 20px #4b2c7010;
}

.hero-card::after {
  position: absolute;
  right: -48px;
  top: -78px;
  width: 210px;
  height: 210px;
  border-radius: 50%;
  background: #e9d8f6;
  opacity: 0.35;
  content: '';
  pointer-events: none;
}

.hero-mark {
  position: relative;
  z-index: 1;
  display: grid;
  width: 72px;
  height: 72px;
  flex: 0 0 72px;
  place-items: center;
  border: 1px solid #e4d1f1;
  border-radius: 23px;
  background: #fffafd;
  color: var(--md-primary, #8051b7);
  box-shadow: 0 5px 18px #68418b12;
}

.hero-copy {
  position: relative;
  z-index: 1;
  min-width: 0;
}

.eyebrow {
  margin: 0 0 7px;
  color: var(--md-primary, #8051b7);
  font-size: 10px;
  font-weight: 800;
  letter-spacing: 1.5px;
}

.hero-copy h1 {
  margin: 0;
  color: var(--md-dark, #352445);
  font-size: clamp(25px, 3vw, 34px);
  line-height: 1.2;
  letter-spacing: -1px;
}

.hero-date {
  display: flex;
  align-items: flex-start;
  gap: 8px;
  margin: 12px 0 0;
  color: var(--md-muted, #796a88);
  font-size: 14px;
  line-height: 1.5;
}

.hero-date svg {
  flex: 0 0 auto;
  margin-top: 1px;
  color: var(--md-primary, #8051b7);
}

.intensity-card {
  position: relative;
  z-index: 1;
  min-width: 0;
  padding: 16px 17px;
  border: 1px solid #e8d9f1;
  border-radius: 19px;
  background: #fffafd;
}

.intensity-heading {
  display: flex;
  align-items: baseline;
  justify-content: space-between;
  gap: 10px;
}

.intensity-heading > span {
  color: var(--md-muted, #796a88);
  font-size: 11px;
  font-weight: 650;
}

.intensity-heading strong {
  color: var(--md-primary, #8051b7);
  font-size: 25px;
  line-height: 1;
  white-space: nowrap;
}

.intensity-heading small {
  margin-left: 2px;
  color: var(--md-muted, #796a88);
  font-size: 12px;
}

.intensity-track {
  height: 8px;
  margin-top: 13px;
  overflow: hidden;
  border-radius: 99px;
  background: #eee5f4;
}

.intensity-track span {
  display: block;
  height: 100%;
  border-radius: inherit;
  background: linear-gradient(90deg, #c8a4e5, #8051b7);
  transition: width 0.25s ease;
}

.intensity-card p {
  margin: 8px 0 0;
  color: var(--md-primary, #8051b7);
  font-size: 11px;
  font-weight: 700;
}

.intensity-low .intensity-heading strong,
.intensity-low p {
  color: #8653b7;
}

.intensity-medium .intensity-heading strong,
.intensity-medium p {
  color: #7448a8;
}

.intensity-high .intensity-heading strong,
.intensity-high p {
  color: #633397;
}

.content-card {
  min-width: 0;
  margin-bottom: 18px;
  padding: clamp(20px, 2.5vw, 27px);
  border: 1px solid var(--md-border, #e6d9ef);
  border-radius: 24px;
  background: var(--md-card, #fff);
  box-shadow: 0 5px 20px #4b2c700a;
}

.section-heading {
  display: flex;
  align-items: center;
  gap: 13px;
  margin-bottom: 21px;
}

.section-icon {
  display: grid;
  width: 43px;
  height: 43px;
  flex: 0 0 43px;
  place-items: center;
  border-radius: 15px;
  background: var(--md-soft, #f3e7fb);
  color: var(--md-primary, #8051b7);
}

.section-heading h2 {
  margin: 0;
  color: var(--md-dark, #352445);
  font-size: 18px;
  letter-spacing: -0.3px;
}

.section-heading p {
  margin: 4px 0 0;
  color: var(--md-muted, #796a88);
  font-size: 12px;
  line-height: 1.5;
}

.metrics-grid {
  display: grid;
  grid-template-columns: repeat(4, minmax(0, 1fr));
  gap: 12px;
}

.metric-card {
  display: flex;
  align-items: flex-start;
  gap: 11px;
  min-width: 0;
  min-height: 112px;
  padding: 15px 13px;
  border: 1px solid #f0e7f5;
  border-radius: 17px;
  background: #fbf7fe;
}

.metric-icon {
  display: grid;
  width: 34px;
  height: 34px;
  flex: 0 0 34px;
  place-items: center;
  border-radius: 12px;
  background: #f0e4f8;
  color: #9568bf;
}

.location-icon :deep(svg) {
  width: 19px;
  height: 19px;
}

.metric-copy {
  display: grid;
  align-content: start;
  gap: 7px;
  min-width: 0;
}

.metric-label,
.description-label {
  color: var(--md-muted, #796a88);
  font-size: 11px;
  font-weight: 650;
  line-height: 1.4;
}

.metric-copy strong {
  color: var(--md-dark, #352445);
  font-size: 13px;
  font-weight: 700;
  line-height: 1.5;
  overflow-wrap: anywhere;
}

.description-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 13px;
}

.description-block {
  min-width: 0;
  padding: 17px 18px;
  border: 1px solid #f0e7f5;
  border-radius: 17px;
  background: #fbf7fe;
}

.description-block p {
  margin: 8px 0 0;
  color: var(--md-dark, #352445);
  font-size: 13px;
  line-height: 1.7;
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}

.related-grid {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 13px;
}

.related-card {
  min-width: 0;
  padding: 17px;
  border: 1px solid #f0e7f5;
  border-radius: 18px;
  background: #fbf7fe;
}

.related-heading {
  display: flex;
  align-items: center;
  gap: 9px;
  margin-bottom: 14px;
}

.related-symbol {
  display: grid;
  width: 34px;
  height: 34px;
  flex: 0 0 34px;
  place-items: center;
  border-radius: 12px;
  background: #f0e4f8;
  color: #9568bf;
}

.related-heading h3 {
  min-width: 0;
  margin: 0;
  color: var(--md-dark, #352445);
  font-size: 14px;
}

.related-count {
  display: grid;
  min-width: 23px;
  height: 23px;
  margin-left: auto;
  padding: 0 6px;
  place-items: center;
  border-radius: 99px;
  background: #efe3fa;
  color: #7448a8;
  font-size: 11px;
  font-weight: 750;
}

.related-list {
  display: grid;
  gap: 11px;
}

.related-item {
  display: flex;
  align-items: flex-start;
  gap: 9px;
  min-width: 0;
}

.item-dot {
  width: 7px;
  height: 7px;
  flex: 0 0 7px;
  margin-top: 6px;
  border-radius: 50%;
  background: #a77acb;
}

.related-item > div {
  min-width: 0;
}

.related-item strong {
  display: block;
  color: var(--md-dark, #352445);
  font-size: 12px;
  line-height: 1.5;
  overflow-wrap: anywhere;
}

.related-item p {
  margin: 3px 0 0;
  color: var(--md-muted, #796a88);
  font-size: 11px;
  line-height: 1.5;
  overflow-wrap: anywhere;
}

.record-actions {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 20px;
  margin-top: 22px;
  padding: 20px 22px;
  border: 1px solid var(--md-border, #e6d9ef);
  border-radius: 22px;
  background: linear-gradient(110deg, #f7effc, #fffafd);
}

.action-copy {
  display: grid;
  gap: 5px;
  min-width: 0;
}

.action-copy strong {
  color: var(--md-dark, #352445);
  font-size: 14px;
}

.action-copy span {
  color: var(--md-muted, #796a88);
  font-size: 12px;
  line-height: 1.5;
}

.action-buttons {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 10px;
}

.button {
  display: inline-flex;
  min-height: 43px;
  align-items: center;
  justify-content: center;
  padding: 11px 17px;
  border: 1px solid transparent;
  border-radius: 999px;
  font: inherit;
  font-size: 12px;
  font-weight: 700;
  text-decoration: none;
  cursor: pointer;
  transition:
    background 0.18s ease,
    box-shadow 0.18s ease,
    border-color 0.18s ease;
}

.button-primary {
  color: #fff;
  background: linear-gradient(100deg, #9c70cd, #7548ad);
  box-shadow: 0 4px 12px #8051b729;
}

.button-primary:hover {
  box-shadow: 0 6px 16px #8051b73d;
}

.button-danger {
  color: #a43e5d;
  border-color: #edcbd8;
  background: #fff8fa;
}

.button-danger:hover:not(:disabled) {
  border-color: #dfa9bd;
  background: #fff0f5;
}

.button:disabled {
  opacity: 0.55;
  cursor: not-allowed;
}

.button:focus-visible,
.back-link:focus-visible,
.footer-link:focus-visible {
  outline: 2px solid #8453b7;
  outline-offset: 3px;
}

.delete-error {
  margin-top: 14px;
  padding: 15px 17px;
  border: 1px solid #f0c6d4;
  border-radius: 15px;
  color: #872e55;
  background: #fff0f5;
}

.delete-error strong {
  display: block;
  margin-bottom: 5px;
  font-size: 13px;
}

.delete-error p {
  margin: 0;
  font-size: 12px;
  line-height: 1.55;
  overflow-wrap: anywhere;
}

.details-footer {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  margin-top: 19px;
  padding: 4px 2px 0;
}

.created-at {
  display: flex;
  align-items: center;
  gap: 7px;
  margin: 0;
  color: var(--md-muted, #796a88);
  font-size: 11px;
}

.created-at svg {
  flex: 0 0 auto;
}

.footer-link {
  white-space: nowrap;
}

.state-card {
  display: grid;
  justify-items: center;
  gap: 11px;
  padding: 55px 24px;
  border: 1px solid var(--md-border, #e6d9ef);
  border-radius: 24px;
  background: var(--md-card, #fff);
  text-align: center;
  box-shadow: 0 5px 20px #4b2c700a;
}

.state-card h2 {
  margin: 3px 0 0;
  color: var(--md-dark, #352445);
  font-size: 19px;
}

.state-card p {
  max-width: 440px;
  margin: 0;
  color: var(--md-muted, #796a88);
  font-size: 13px;
  line-height: 1.6;
  overflow-wrap: anywhere;
}

.state-icon {
  display: grid;
  width: 48px;
  height: 48px;
  place-items: center;
  border-radius: 50%;
  color: #a43e5d;
  background: #fff0f5;
  font-size: 22px;
  font-weight: 800;
}

.error-state h2 {
  color: #a43e5d;
}

.button-secondary {
  color: var(--md-primary, #8051b7);
  border-color: var(--md-border, #e6d9ef);
  background: #fff;
}

.button-secondary:hover {
  background: var(--md-soft, #f3e7fb);
}

.spinner {
  width: 34px;
  height: 34px;
  border: 3px solid #e8d8f6;
  border-top-color: var(--md-primary, #8051b7);
  border-radius: 50%;
  animation: spin 0.75s linear infinite;
}

@keyframes spin {
  to {
    transform: rotate(360deg);
  }
}

@media (max-width: 950px) {
  .hero-card {
    grid-template-columns: auto minmax(0, 1fr);
  }

  .intensity-card {
    grid-column: 1 / -1;
  }

  .metrics-grid {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }

  .related-grid {
    grid-template-columns: 1fr;
  }
}

@media (max-width: 650px) {
  .details-topbar {
    align-items: flex-start;
  }

  .record-caption {
    padding-top: 10px;
    text-align: right;
  }

  .hero-card {
    grid-template-columns: 1fr;
    gap: 15px;
    padding: 21px;
    border-radius: 22px;
  }

  .hero-mark {
    width: 58px;
    height: 58px;
    flex-basis: 58px;
    border-radius: 19px;
  }

  .hero-copy h1 {
    font-size: 27px;
  }

  .intensity-card {
    grid-column: auto;
  }

  .content-card {
    padding: 19px;
    border-radius: 21px;
  }

  .section-heading {
    align-items: flex-start;
    margin-bottom: 16px;
  }

  .section-heading h2 {
    font-size: 16px;
  }

  .metrics-grid,
  .description-grid {
    grid-template-columns: 1fr;
  }

  .metric-card {
    min-height: auto;
  }

  .record-actions {
    align-items: stretch;
    flex-direction: column;
    padding: 18px;
  }

  .action-buttons {
    align-items: stretch;
    flex-direction: column;
  }

  .action-buttons .button {
    width: 100%;
  }

  .details-footer {
    align-items: flex-start;
    flex-direction: column;
  }
}

@media (prefers-reduced-motion: reduce) {
  *,
  *::before,
  *::after {
    scroll-behavior: auto !important;
    animation-duration: 0.01ms !important;
    animation-iteration-count: 1 !important;
    transition-duration: 0.01ms !important;
  }
}
</style>
