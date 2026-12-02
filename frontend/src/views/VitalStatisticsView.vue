<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { getVitalMeasurements, getVitalMeasurementStatistics } from '@/api/vitalMeasurements'
import type { VitalMeasurement, VitalMeasurementStatistics, VitalMeasurementStatisticsPeriod } from '@/types/vitalMeasurement'
import VitalTrendChart from '@/components/diary/statistics/VitalTrendChart.vue'

type Preset = 'week' | 'month' | 'threeMonths' | 'sixMonths' | 'year' | 'custom' | 'allTime'
const options: { value: Preset; label: string }[] = [
  { value: 'week', label: 'Неделя' }, { value: 'month', label: 'Месяц' },
  { value: 'threeMonths', label: '3 месяца' }, { value: 'sixMonths', label: 'Полгода' },
  { value: 'year', label: 'Год' }, { value: 'custom', label: 'Свой период' },
  { value: 'allTime', label: 'Всё время' },
]
function dateKey(date: Date): string {
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`
}
function addDays(day: string, count: number): string {
  const date = new Date(`${day}T00:00:00`)
  date.setDate(date.getDate() + count)
  return dateKey(date)
}
function addMonths(day: string, count: number): string {
  const date = new Date(`${day}T00:00:00`)
  const originalDay = date.getDate()
  date.setDate(1)
  date.setMonth(date.getMonth() + count)
  const last = new Date(date.getFullYear(), date.getMonth() + 1, 0).getDate()
  date.setDate(Math.min(originalDay, last))
  return dateKey(date)
}
function validDay(day: string): boolean {
  return /^\d{4}-\d{2}-\d{2}$/.test(day) && dateKey(new Date(`${day}T00:00:00`)) === day
}
const today = dateKey(new Date())
const selected = ref<Preset>('month')
const customFrom = ref(addMonths(today, -1))
const customTo = ref(today)
const range = computed(() => {
  let from: string
  let to = today
  switch (selected.value) {
    case 'allTime': return null
    case 'week': from = addDays(today, -6); break
    case 'month': from = addMonths(today, -1); break
    case 'threeMonths': from = addMonths(today, -3); break
    case 'sixMonths': from = addMonths(today, -6); break
    case 'year': from = addMonths(today, -12); break
    case 'custom': from = customFrom.value; to = customTo.value; break
  }
  if (!validDay(from) || !validDay(to) || from > to || to > today) return null
  return { from, to }
})
const invalidRange = computed(() => selected.value !== 'allTime' && range.value === null)
const period = computed<VitalMeasurementStatisticsPeriod>(() => {
  if (!range.value) return {}
  // Local calendar boundaries, converted to UTC for the API's inclusive timestamp filters.
  const start = new Date(`${range.value.from}T00:00:00`)
  const end = new Date(`${addDays(range.value.to, 1)}T00:00:00`)
  const lastMillisecond = new Date(end.getTime() - 1).toISOString()
  return { from: start.toISOString(), to: lastMillisecond.replace(/\.999Z$/, '.999999Z') }
})
const stats = ref<VitalMeasurementStatistics | null>(null)
const measurements = ref<VitalMeasurement[]>([])
const loading = ref(false)
const error = ref('')
let generation = 0
async function load(): Promise<void> {
  const request = ++generation
  stats.value = null
  measurements.value = []
  error.value = ''
  loading.value = false
  if (invalidRange.value) return
  const filters = { ...period.value }
  loading.value = true
  try {
    const summary = await getVitalMeasurementStatistics(filters)
    if (request !== generation) return
    const result = new Map<string, VitalMeasurement>()
    let page = 1
    while (summary.measurementCount > 0) {
      const response = await getVitalMeasurements({ ...filters, page, pageSize: 100, sortBy: 'date', sortDirection: 'asc' })
      if (request !== generation) return
      for (const measurement of response.items) result.set(measurement.id, measurement)
      if (page >= response.totalPages) break
      page++
    }
    if (result.size !== summary.measurementCount) throw new Error('Список измерений изменился во время загрузки. Повторите запрос.')
    measurements.value = [...result.values()].sort((a, b) => Date.parse(a.measuredAt) - Date.parse(b.measuredAt) || a.id.localeCompare(b.id))
    stats.value = summary
  } catch (e) {
    if (request === generation) error.value = e instanceof Error ? e.message : 'Не удалось загрузить статистику.'
  } finally {
    if (request === generation) loading.value = false
  }
}
watch([selected, range], () => { void load() }, { immediate: true })
onBeforeUnmount(() => { generation++ })
const dateLabel = (day: string) => new Date(`${day}T00:00:00`).toLocaleDateString('ru-RU')
const rangeLabel = computed(() => {
  if (selected.value === 'allTime') {
    const first = measurements.value[0]
    const last = measurements.value[measurements.value.length - 1]
    return first && last ? `Вся история измерений: ${dateLabel(dateKey(new Date(first.measuredAt)))} — ${dateLabel(dateKey(new Date(last.measuredAt)))}` : 'Вся история измерений'
  }
  return range.value ? `${dateLabel(range.value.from)} — ${dateLabel(range.value.to)}` : 'Укажите корректные даты'
})
const format = (value: number | null | undefined) => value == null ? '—' : new Intl.NumberFormat('ru-RU', { maximumFractionDigits: 1 }).format(value)
const cards = computed(() => {
  const s = stats.value
  return [
    { label: 'Всего измерений', value: format(s?.measurementCount), detail: selected.value === 'allTime' ? 'За всё время' : 'За выбранный период' },
    { label: 'Среднее систолическое давление', value: format(s?.averageSystolicPressure), detail: `Мин. ${format(s?.minSystolicPressure)} · макс. ${format(s?.maxSystolicPressure)} мм рт. ст.` },
    { label: 'Среднее диастолическое давление', value: format(s?.averageDiastolicPressure), detail: `Мин. ${format(s?.minDiastolicPressure)} · макс. ${format(s?.maxDiastolicPressure)} мм рт. ст.` },
    { label: 'Средний пульс', value: format(s?.averagePulse), detail: `Мин. ${format(s?.minPulse)} · макс. ${format(s?.maxPulse)} уд/мин` },
  ]
})
// Aggregate only for display. Summary statistics always come from all API records.
const grouping = computed(() => {
  const first = measurements.value[0]
  const last = measurements.value[measurements.value.length - 1]
  const span = first && last ? (Date.parse(last.measuredAt) - Date.parse(first.measuredAt)) / 86400000 : 0
  return span > 150 ? 'month' : span > 45 || measurements.value.length > 150 ? 'day' : 'measurement'
})
const chartDescription = computed(() => grouping.value === 'month' ? 'Средние значения по месяцам с измерениями' : grouping.value === 'day' ? 'Средние значения по дням с измерениями' : 'Отдельные измерения в хронологическом порядке')
const chartData = computed(() => {
  const buckets = new Map<string, { time: number; label: string; count: number; systolic: number; diastolic: number; pulse: number }>()
  for (const m of measurements.value) {
    const date = new Date(m.measuredAt)
    const day = dateKey(date)
    const mode = grouping.value
    const key = mode === 'month' ? day.slice(0, 7) : mode === 'day' ? day : m.id
    const time = mode === 'month' ? new Date(`${day.slice(0, 7)}-01T00:00:00`).getTime() : mode === 'day' ? new Date(`${day}T00:00:00`).getTime() : date.getTime()
    const label = mode === 'month' ? date.toLocaleDateString('ru-RU', { month: 'long', year: 'numeric' }) : mode === 'day' ? date.toLocaleDateString('ru-RU') : date.toLocaleString('ru-RU')
    const bucket = buckets.get(key) ?? { time, label, count: 0, systolic: 0, diastolic: 0, pulse: 0 }
    bucket.count++
    bucket.systolic += m.systolicPressure
    bucket.diastolic += m.diastolicPressure
    bucket.pulse += m.pulse
    buckets.set(key, bucket)
  }
  return [...buckets.values()].sort((a, b) => a.time - b.time)
})
function makePoints(key: 'systolic' | 'diastolic' | 'pulse') {
  return chartData.value.map((bucket) => ({ time: bucket.time, label: grouping.value === 'measurement' ? bucket.label : `${bucket.label} (${bucket.count} изм.)`, value: bucket[key] / bucket.count }))
}
const pressureSeries = computed(() => [
  { label: 'Систолическое', color: '#7950b4', points: makePoints('systolic') },
  { label: 'Диастолическое', color: '#33877d', points: makePoints('diastolic') },
])
const pulseSeries = computed(() => [{ label: 'Пульс', color: '#7950b4', points: makePoints('pulse') }])
</script>

<template>
  <div class="vital-statistics">
    <section class="panel">
      <h2>Период анализа</h2>
      <p class="muted">{{ rangeLabel }}</p>
      <div class="period-options">
        <button v-for="option in options" :key="option.value" type="button" :class="{ active: selected === option.value }" :aria-pressed="selected === option.value" @click="selected = option.value">{{ option.label }}</button>
      </div>
      <div v-if="selected === 'custom'" class="custom-period">
        <label>Начало периода<input v-model="customFrom" type="date" :max="today" /></label>
        <label>Конец периода<input v-model="customTo" type="date" :min="customFrom" :max="today" /></label>
      </div>
    </section>
    <p v-if="invalidRange" class="error" role="alert">Укажите обе даты. Начало не может быть позже окончания, а окончание — позже сегодняшнего дня.</p>
    <p v-else-if="loading" class="panel muted" role="status">Загружаем статистику измерений…</p>
    <div v-else-if="error" class="error" role="alert">{{ error }} <button type="button" class="retry" @click="load">Повторить</button></div>
    <template v-else-if="stats">
      <section class="metrics-grid" aria-label="Сводные показатели">
        <article v-for="card in cards" :key="card.label" class="metric-card">
          <span>{{ card.label }}</span><strong>{{ card.value }}</strong><small>{{ card.detail }}</small>
        </article>
      </section>
      <p v-if="!stats.measurementCount" class="panel muted">Нет измерений за этот период. <RouterLink :to="{ name: 'vital-measurements' }">Перейти к измерениям</RouterLink>.</p>
      <template v-else>
        <VitalTrendChart title="Динамика артериального давления" :description="chartDescription" unit="мм рт. ст." :series="pressureSeries" />
        <VitalTrendChart title="Динамика пульса" :description="chartDescription" unit="уд/мин" :series="pulseSeries" />
        <p class="muted note">Сводные показатели учитывают все измерения выбранного периода. Минимум и максимум каждого показателя рассчитаны независимо. Линии соединяют имеющиеся записи; между ними измерения могут отсутствовать.</p>
      </template>
    </template>
  </div>
</template>

<style scoped>
.vital-statistics { display: grid; gap: 18px; }
.panel { min-width: 0; padding: 24px; border: 1px solid var(--md-border); border-radius: 24px; background: var(--md-card); box-shadow: 0 5px 20px #4b2c7010; }
h2 { margin: 0 0 15px; color: var(--md-dark); font-size: 19px; }
.muted { color: var(--md-muted); margin: 6px 0; }
.period-options { display: flex; flex-wrap: wrap; gap: 9px; margin-top: 16px; }
.period-options button, .retry { padding: 10px 17px; border: 1px solid var(--md-border); border-radius: 12px; background: var(--md-card); color: var(--md-dark); font: inherit; font-size: 13px; font-weight: 600; cursor: pointer; }
.period-options button:hover, .retry:hover { border-color: #b58dd8; background: #f4e9fb; }
.period-options button.active { background: var(--md-primary); border-color: var(--md-primary); color: white; }
.custom-period { display: flex; flex-wrap: wrap; gap: 16px; margin-top: 20px; }
.custom-period label { display: grid; gap: 7px; font-size: 12px; color: var(--md-muted); }
.custom-period input { min-height: 42px; padding: 8px 11px; border: 1px solid var(--md-border); border-radius: 10px; color: var(--md-dark); background: var(--md-card); font: inherit; }
.metrics-grid { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 13px; }
.metric-card { display: grid; align-content: start; gap: 8px; padding: 18px; border: 1px solid var(--md-border); border-radius: 18px; background: var(--md-card); min-width: 0; }
.metric-card span { font-size: 13px; color: var(--md-muted); }
.metric-card strong { color: var(--md-dark); font-size: clamp(24px, 3vw, 32px); }
.metric-card small, .note { color: var(--md-muted); font-size: 12px; line-height: 1.5; }
.error { padding: 15px; background: #fce9ed; color: #892d45; border-radius: 12px; }
button:focus-visible, input:focus-visible { outline: 3px solid #9161c8; outline-offset: 3px; }
@media (max-width: 900px) { .metrics-grid { grid-template-columns: repeat(2, minmax(0, 1fr)); } }
@media (max-width: 480px) { .panel { padding: 16px; } .metric-card { padding: 13px; } .metrics-grid { gap: 9px; } }
</style>
