<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { getMigraineAttacks } from '@/api/migraineAttacks'
import { getVitalMeasurements } from '@/api/vitalMeasurements'
import type { MigraineAttack, PagedResponse } from '@/types/migraineAttack'
import type { VitalMeasurement } from '@/types/vitalMeasurement'
import CombinedTrendChart from '@/components/diary/statistics/CombinedTrendChart.vue'
import { addDays, addMonths, analyze, dateKey, timestampPeriod, validDay } from '@/utils/combinedAnalytics'
import type { CalendarRange } from '@/utils/combinedAnalytics'

type Preset = 'week' | 'month' | 'threeMonths' | 'sixMonths' | 'year' | 'custom' | 'allTime'
const options: { value: Preset; label: string }[] = [
  { value: 'week', label: 'Неделя' }, { value: 'month', label: 'Месяц' },
  { value: 'threeMonths', label: '3 месяца' }, { value: 'sixMonths', label: 'Полгода' },
  { value: 'year', label: 'Год' }, { value: 'custom', label: 'Свой период' },
  { value: 'allTime', label: 'Всё время' },
]
const today = dateKey(new Date())
const selected = ref<Preset>('month')
const customFrom = ref(addMonths(today, -1))
const customTo = ref(today)
const range = computed<CalendarRange | null>(() => {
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
  return validDay(from) && validDay(to) && from <= to && to <= today ? { from, to } : null
})
const invalidRange = computed(() => selected.value !== 'allTime' && range.value === null)
const attacks = ref<MigraineAttack[]>([])
const measurements = ref<VitalMeasurement[]>([])
const loading = ref(false)
const loaded = ref(false)
const error = ref('')
let generation = 0
async function collect<T extends { id: string }>(fetchPage: (page: number) => Promise<PagedResponse<T>>, request: number): Promise<T[]> {
  const result = new Map<string, T>()
  let expected: number | undefined
  for (let page = 1; ; page++) {
    if (request !== generation) return []
    const response = await fetchPage(page)
    if (request !== generation) return []
    expected ??= response.totalCount
    if (response.totalCount !== expected) throw new Error('Данные изменились во время загрузки. Повторите запрос.')
    for (const item of response.items) result.set(item.id, item)
    if (page >= response.totalPages) break
  }
  if (result.size !== expected) throw new Error('Не удалось получить все записи. Повторите запрос.')
  return [...result.values()]
}
async function load(): Promise<void> {
  const request = ++generation
  attacks.value = []
  measurements.value = []
  loaded.value = false
  error.value = ''
  loading.value = false
  if (invalidRange.value) return
  const r = range.value
  const attackFilter = r ? { fromDate: r.from, toDate: r.to } : {}
  const measurementFilter = timestampPeriod(r)
  loading.value = true
  try {
    const [a, m] = await Promise.all([
      collect(page => getMigraineAttacks({ ...attackFilter, page, pageSize: 100, sortBy: 'date', sortDirection: 'asc' }), request),
      collect(page => getVitalMeasurements({ ...measurementFilter, page, pageSize: 100, sortBy: 'date', sortDirection: 'asc' }), request),
    ])
    if (request !== generation) return
    attacks.value = a
    measurements.value = m
    loaded.value = true
  } catch (e) {
    if (request === generation) error.value = e instanceof Error ? e.message : 'Не удалось загрузить данные.'
  } finally {
    if (request === generation) loading.value = false
  }
}
watch([selected, range], () => { void load() }, { immediate: true })
onBeforeUnmount(() => { generation++ })
const effectiveRange = computed<CalendarRange>(() => {
  if (range.value) return range.value
  let from = ''
  let to = ''
  function include(start: string, end: string) {
    if (!from || start < from) from = start
    if (!to || end > to) to = end
  }
  for (const a of attacks.value) include(a.startDate, a.endDate)
  for (const m of measurements.value) { const day = dateKey(new Date(m.measuredAt)); include(day, day) }
  return { from: from || today, to: to || today }
})
const result = computed(() => analyze(attacks.value, measurements.value, effectiveRange.value))
const formatDate = (day: string) => new Date(`${day}T00:00:00`).toLocaleDateString('ru-RU')
const format = (v: number | null) => v === null ? '—' : new Intl.NumberFormat('ru-RU', { maximumFractionDigits: 1 }).format(v)
const metrics = [
  { key: 'systolic', label: 'Систолическое давление', unit: 'мм рт. ст.' },
  { key: 'diastolic', label: 'Диастолическое давление', unit: 'мм рт. ст.' },
  { key: 'pulse', label: 'Пульс', unit: 'уд/мин' },
] as const
const sufficient = computed(() => result.value.withAttack.days >= 3 && result.value.withoutAttack.days >= 3)
const observations = computed(() => {
  if (!sufficient.value) return []
  return metrics.map(metric => {
    const a = result.value.withAttack[metric.key]!
    const b = result.value.withoutAttack[metric.key]!
    const diff = Math.round((a - b) * 10) / 10
    return { label: metric.label, text: diff === 0 ? 'Средние значения совпадают при округлении до 0,1.' : `Среднее в дни с зарегистрированными приступами ${diff > 0 ? 'выше' : 'ниже'} на ${format(Math.abs(diff))} ${metric.unit}.` }
  })
})
const domain = computed(() => ({ from: new Date(`${effectiveRange.value.from}T00:00:00`).getTime(), to: new Date(`${addDays(effectiveRange.value.to, 1)}T00:00:00`).getTime() }))
const highlights = computed(() => result.value.intervals.map(i => ({ from: new Date(`${i.from}T00:00:00`).getTime(), to: new Date(`${addDays(i.to, 1)}T00:00:00`).getTime() })))
function points(key: 'systolic' | 'diastolic' | 'pulse') {
  return result.value.daily.flatMap(d => d[key] === null ? [] : [{ time: new Date(`${d.day}T12:00:00`).getTime(), label: `${formatDate(d.day)} (${d.count} изм.)`, value: d[key] }])
}
const pressureSeries = computed(() => [
  { label: 'Систолическое', color: '#7950b4', points: points('systolic') },
  { label: 'Диастолическое', color: '#33877d', points: points('diastolic') },
])
const pulseSeries = computed(() => [{ label: 'Пульс', color: '#7950b4', points: points('pulse') }])
</script>

<template>
  <div class="combined-page">
    <section class="panel">
      <h2>Период анализа</h2>
      <p class="muted">{{ invalidRange ? 'Укажите корректные даты' : selected === 'allTime' && !loaded ? 'Вся история записей' : selected === 'allTime' && !attacks.length && !measurements.length ? 'Вся история записей' : `${formatDate(effectiveRange.from)} — ${formatDate(effectiveRange.to)}` }}</p>
      <div class="period-options">
        <button v-for="option in options" :key="option.value" type="button" :class="{ active: selected === option.value }" :aria-pressed="selected === option.value" @click="selected = option.value">{{ option.label }}</button>
      </div>
      <div v-if="selected === 'custom'" class="custom-period">
        <label>Начало периода<input v-model="customFrom" type="date" :max="today" /></label>
        <label>Конец периода<input v-model="customTo" type="date" :min="customFrom" :max="today" /></label>
      </div>
    </section>
    <p v-if="invalidRange" class="error" role="alert">Укажите обе даты. Начало должно быть не позже окончания, а окончание — не позже сегодняшнего дня.</p>
    <p v-else-if="loading" class="panel muted" role="status">Загружаем приступы и измерения…</p>
    <div v-else-if="error" class="error" role="alert">{{ error }} <button class="retry" type="button" @click="load">Повторить</button></div>
    <template v-else-if="loaded">
      <section class="metrics-grid" aria-label="Количество записей">
        <article class="panel metric"><span>Приступы в периоде</span><strong>{{ result.attackCount }}</strong><small>Включая пересекающие границы периода</small></article>
        <article class="panel metric"><span>Дни с зарегистрированными приступами</span><strong>{{ result.migraineDays }}</strong><small>Без повторного счёта пересечений</small></article>
        <article class="panel metric"><span>Измерения давления и пульса</span><strong>{{ result.total }}</strong><small>За выбранный период</small></article>
      </section>
      <section class="panel">
        <h2>Сравнение по календарным дням</h2>
        <p class="muted">К группе с приступами относятся измерения в любой календарный день зарегистрированного приступа, включая многодневные приступы.</p>
        <div class="table-scroll"><table>
          <thead><tr><th>Показатель</th><th>Дни с зарегистрированными приступами</th><th>Дни без зарегистрированных приступов</th></tr></thead>
          <tbody>
            <tr><th>Измерения</th><td>{{ result.withAttack.count }}</td><td>{{ result.withoutAttack.count }}</td></tr>
            <tr><th>Дни с измерениями</th><td>{{ result.withAttack.days }}</td><td>{{ result.withoutAttack.days }}</td></tr>
            <tr v-for="metric in metrics" :key="metric.key"><th>{{ metric.label }}<small>{{ metric.unit }}</small></th><td>{{ format(result.withAttack[metric.key]) }}</td><td>{{ format(result.withoutAttack[metric.key]) }}</td></tr>
          </tbody>
        </table></div>
        <p class="note">Средние рассчитаны по всем отдельным измерениям, а не по средним за дни. Дни без записей не считаются днями без симптомов и не добавляют нулевых значений.</p>
      </section>
      <template v-if="result.total">
        <CombinedTrendChart title="Совместная динамика давления" description="Средние по дням с измерениями" unit="мм рт. ст." :series="pressureSeries" :domain="domain" :highlights="highlights" />
        <CombinedTrendChart title="Совместная динамика пульса" description="Средние по дням с измерениями" unit="уд/мин" :series="pulseSeries" :domain="domain" :highlights="highlights" />
        <p class="note">Точки отражают средние за день, а не конкретное время измерения. Линии соединяют имеющиеся записи; между ними измерения могут отсутствовать. Выделение дня не означает, что измерение выполнено непосредственно во время приступа.</p>
      </template>
      <p v-else class="panel muted">Нет измерений за выбранный период. <RouterLink :to="{ name: 'vital-measurements' }">Перейти к измерениям</RouterLink>.</p>
      <section class="panel">
        <h2>Связанные измерения</h2>
        <p class="muted">Отдельное сравнение по явно указанной связи с приступом, независимо от совпадения календарной даты.</p>
        <div class="table-scroll"><table>
          <thead><tr><th>Показатель</th><th>Связь указана</th><th>Связь не указана</th></tr></thead>
          <tbody>
            <tr><th>Измерения</th><td>{{ result.linked.count }}</td><td>{{ result.unlinked.count }}</td></tr>
            <tr v-for="metric in metrics" :key="metric.key"><th>{{ metric.label }}<small>{{ metric.unit }}</small></th><td>{{ format(result.linked[metric.key]) }}</td><td>{{ format(result.unlinked[metric.key]) }}</td></tr>
          </tbody>
        </table></div>
        <h3>Показатели по интенсивности связанных приступов</h3>
        <p v-if="!result.intensity.length" class="muted">Нет измерений с привязкой к приступу, попадающему в выбранный период.</p>
        <div v-else class="table-scroll"><table>
          <thead><tr><th>Интенсивность</th><th>Приступы</th><th>Измерения</th><th>Среднее верхнее</th><th>Среднее нижнее</th><th>Средний пульс</th></tr></thead>
          <tbody><tr v-for="item in result.intensity" :key="item.intensity"><th>{{ item.intensity }}/10</th><td>{{ item.attackCount }}</td><td>{{ item.count }}</td><td>{{ format(item.systolic) }}</td><td>{{ format(item.diastolic) }}</td><td>{{ format(item.pulse) }}</td></tr></tbody>
        </table></div>
        <p class="note">Давление — мм рт. ст., пульс — уд/мин. Учитываются только измерения с явной связью с приступом из выбранного периода.</p>
        <p v-if="result.unmatchedLinks" class="note">Измерений со связью, но без доступного в периоде приступа: {{ result.unmatchedLinks }}. Они учтены в группе связанных измерений, но не в таблице интенсивности.</p>
      </section>
      <section class="panel">
        <h2>Возможные закономерности</h2>
        <p v-if="!sufficient" class="muted">Недостаточно данных для описательного сравнения: необходимо не менее 3 разных дней с измерениями в каждой календарной группе.</p>
        <div v-else class="observations"><article v-for="item in observations" :key="item.label"><strong>{{ item.label }}</strong><p>{{ item.text }}</p></article></div>
        <p class="note">Порог выбран для отображения описательной сводки, а не для статистической значимости. Различия могут зависеть от частоты измерений, времени суток, лекарств и других факторов. Они не доказывают причинную связь и не являются медицинским заключением.</p>
      </section>
    </template>
  </div>
</template>

<style scoped>
.combined-page { display: grid; gap: 18px; min-width: 0; }
.panel { min-width: 0; padding: 24px; border: 1px solid var(--md-border); border-radius: 24px; background: var(--md-card); box-shadow: 0 5px 20px #4b2c7010; }
h2 { margin: 0 0 12px; color: var(--md-dark); font-size: 19px; }
h3 { margin: 24px 0 10px; font-size: 16px; }
.muted { color: var(--md-muted); margin: 6px 0; line-height: 1.6; }
.note { margin: 12px 0 0; color: var(--md-muted); font-size: 12px; line-height: 1.6; }
.period-options { display: flex; flex-wrap: wrap; gap: 9px; margin-top: 16px; }
.period-options button, .retry { padding: 10px 17px; border: 1px solid var(--md-border); border-radius: 12px; background: var(--md-card); color: var(--md-dark); font: inherit; font-size: 13px; font-weight: 600; cursor: pointer; }
.period-options button:hover, .retry:hover { border-color: #b58dd8; background: #f4e9fb; }
.period-options button.active { background: var(--md-primary); border-color: var(--md-primary); color: white; }
.custom-period { display: flex; flex-wrap: wrap; gap: 16px; margin-top: 20px; }
.custom-period label { display: grid; gap: 7px; font-size: 12px; color: var(--md-muted); }
.custom-period input { min-height: 42px; padding: 8px 11px; border: 1px solid var(--md-border); border-radius: 10px; color: var(--md-dark); background: var(--md-card); font: inherit; }
.metrics-grid { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 13px; }
.metric { display: grid; gap: 8px; align-content: start; }
.metric span, .metric small { color: var(--md-muted); font-size: 12px; }
.metric strong { font-size: 30px; color: var(--md-dark); }
.table-scroll { overflow-x: auto; margin-top: 16px; }
table { width: 100%; border-collapse: collapse; min-width: 480px; font-size: 13px; }
th, td { padding: 12px 10px; border-bottom: 1px solid var(--md-border); text-align: left; vertical-align: middle; }
thead th { background: var(--md-soft); color: var(--md-primary); }
tbody th { font-weight: 600; }
th small { display: block; color: var(--md-muted); font-weight: 400; margin-top: 4px; }
td { font-variant-numeric: tabular-nums; }
.observations { display: grid; gap: 10px; }
.observations article { padding: 14px; border-radius: 12px; background: var(--md-soft); }
.observations p { margin: 6px 0 0; line-height: 1.5; font-size: 13px; }
.error { padding: 15px; background: #fce9ed; color: #892d45; border-radius: 12px; }
button:focus-visible, input:focus-visible { outline: 3px solid #9161c8; outline-offset: 3px; }
@media (max-width: 700px) { .metrics-grid { grid-template-columns: 1fr; } .panel { padding: 17px; } }
</style>
