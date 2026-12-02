<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'

import { getMigraineAttackStatistics } from '@/api/migraineAttacks'

import type {
  MedicationEffectiveness,
  MigraineAttackDailyTrendItem,
  MigraineAttackStatistics,
} from '@/types/migraineAttack'

import { getSymptomLabel, getTriggerLabel } from '@/utils/referenceLabels'

import StatisticsLineChart from '@/components/diary/statistics/StatisticsLineChart.vue'

type PeriodPreset = 'week' | 'month' | 'threeMonths' | 'sixMonths' | 'year' | 'custom' | 'allTime'

interface PeriodRange {
  from: string
  to: string
}

interface ChartBucket {
  label: string
  from: string
  to: string
  attackCount: number
  averageIntensity: number | null
  averageDurationMinutes: number | null
}

interface MedicationEffectivenessSummary {
  medicationId: string
  medicationName: string
  counts: Record<MedicationEffectiveness, number>
  total: number
}

const periodOptions: { value: PeriodPreset; label: string }[] = [
  { value: 'week', label: 'Неделя' },
  { value: 'month', label: 'Месяц' },
  { value: 'threeMonths', label: '3 месяца' },
  { value: 'sixMonths', label: 'Полгода' },
  { value: 'year', label: 'Год' },
  { value: 'custom', label: 'Свой период' },
  { value: 'allTime', label: 'Всё время' },
]

const effectivenessStatuses: {
  value: MedicationEffectiveness
  label: string
  shortLabel: string
  tone: string
}[] = [
  { value: 'Helped', label: 'Помог', shortLabel: 'Помог', tone: 'helped' },
  {
    value: 'PartiallyHelped',
    label: 'Помог частично',
    shortLabel: 'Частично',
    tone: 'partial',
  },
  {
    value: 'DidNotHelp',
    label: 'Не помог',
    shortLabel: 'Не помог',
    tone: 'no-help',
  },
  {
    value: 'NotAssessed',
    label: 'Не оценено',
    shortLabel: 'Не оценено',
    tone: 'not-assessed',
  },
]

function dateKey(date: Date): string {
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`
}

function parseDate(day: string): Date {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(day)
  if (!match) return new Date(Number.NaN)

  // Индексы RegExpExecArray могут быть undefined при noUncheckedIndexedAccess.
  const year = Number(match[1] ?? '')
  const month = Number(match[2] ?? '')
  const date = Number(match[3] ?? '')

  if (
    !Number.isInteger(year) ||
    year < 1 ||
    !Number.isInteger(month) ||
    month < 1 ||
    month > 12 ||
    !Number.isInteger(date) ||
    date < 1 ||
    date > 31
  ) {
    return new Date(Number.NaN)
  }

  const parsed = new Date(year, month - 1, date)

  // Не допускаем автоматическую нормализацию несуществующих дат вроде 31 февраля.
  if (
    parsed.getFullYear() !== year ||
    parsed.getMonth() !== month - 1 ||
    parsed.getDate() !== date
  ) {
    return new Date(Number.NaN)
  }

  return parsed
}

function addDays(day: string, amount: number): string {
  const date = parseDate(day)
  date.setDate(date.getDate() + amount)
  return dateKey(date)
}

function addMonths(day: string, amount: number): string {
  const date = parseDate(day)
  const originalDay = date.getDate()

  date.setDate(1)
  date.setMonth(date.getMonth() + amount)

  const lastDay = new Date(date.getFullYear(), date.getMonth() + 1, 0).getDate()

  date.setDate(Math.min(originalDay, lastDay))

  return dateKey(date)
}

function monthStart(day: string): string {
  return `${day.slice(0, 7)}-01`
}

function dayDifference(from: string, to: string): number {
  const a = parseDate(from)
  const b = parseDate(to)

  return Math.round(
    (Date.UTC(b.getFullYear(), b.getMonth(), b.getDate()) -
      Date.UTC(a.getFullYear(), a.getMonth(), a.getDate())) /
      86400000,
  )
}

function formatDate(day: string): string {
  return parseDate(day).toLocaleDateString('ru-RU')
}

function shortDate(day: string): string {
  return parseDate(day)
    .toLocaleDateString('ru-RU', {
      day: 'numeric',
      month: 'short',
    })
    .replace('.', '')
}

function formatMonth(day: string, showYear: boolean): string {
  return parseDate(day)
    .toLocaleDateString('ru-RU', {
      month: 'short',
      ...(showYear ? { year: '2-digit' as const } : {}),
    })
    .replace('.', '')
}

function formatDuration(minutes: number | null): string {
  if (minutes === null || !Number.isFinite(minutes)) return '—'

  const rounded = Math.round(minutes)

  if (rounded < 60) return `${rounded} мин`

  const hours = Math.floor(rounded / 60)
  const remainingMinutes = rounded % 60

  return remainingMinutes ? `${hours} ч ${remainingMinutes} мин` : `${hours} ч`
}

const today = dateKey(new Date())

const selectedPeriod = ref<PeriodPreset>('month')

const customFromDate = ref(addMonths(today, -1))
const customToDate = ref(today)

const periodRange = computed<PeriodRange | null>(() => {
  let from: string

  switch (selectedPeriod.value) {
    case 'week':
      from = addDays(today, -6)
      break
    case 'month':
      from = addMonths(today, -1)
      break
    case 'threeMonths':
      from = addMonths(today, -3)
      break
    case 'sixMonths':
      from = addMonths(today, -6)
      break
    case 'year':
      from = addMonths(today, -12)
      break
    case 'allTime':
      return null
    case 'custom':
      if (!customFromDate.value || !customToDate.value) return null

      from = customFromDate.value

      if (from > customToDate.value) return null
      break
  }

  return {
    from,
    to: selectedPeriod.value === 'custom' ? customToDate.value : today,
  }
})

const rangeLabel = computed(() => {
  if (selectedPeriod.value === 'allTime') {
    const firstAttackDate = allTimeStatistics.value?.dailyTrend[0]?.date

    return firstAttackDate
      ? 'Вся история наблюдений: ' + formatDate(firstAttackDate) + ' — ' + formatDate(today)
      : 'Вся история наблюдений'
  }

  const range = periodRange.value

  return range
    ? `${formatDate(range.from)} — ${formatDate(range.to)}`
    : 'Укажите корректный диапазон дат'
})

const allTimeStatistics = ref<MigraineAttackStatistics | null>(null)
const periodStatistics = ref<MigraineAttackStatistics | null>(null)

const totalLoading = ref(true)
const totalError = ref('')

const periodLoading = ref(true)
const periodError = ref('')

let periodRequestId = 0
let allTimeRequestId = 0

async function loadAllTimeStatistics(): Promise<void> {
  const request = ++allTimeRequestId

  totalLoading.value = true
  totalError.value = ''

  if (selectedPeriod.value === 'allTime') {
    periodLoading.value = true
    periodError.value = ''
  }

  try {
    const result = await getMigraineAttackStatistics()

    if (request !== allTimeRequestId) return

    allTimeStatistics.value = result

    if (selectedPeriod.value === 'allTime') {
      periodStatistics.value = result
      periodError.value = ''
    }
  } catch (e) {
    if (request !== allTimeRequestId) return

    totalError.value =
      e instanceof Error ? e.message : 'Не удалось загрузить общую статистику.'

    if (selectedPeriod.value === 'allTime') {
      periodStatistics.value = null
    }
  } finally {
    if (request === allTimeRequestId) {
      totalLoading.value = false

      if (selectedPeriod.value === 'allTime') {
        periodLoading.value = false
      }
    }
  }
}

async function loadPeriodStatistics(range: PeriodRange): Promise<void> {
  const request = ++periodRequestId

  periodLoading.value = true
  periodError.value = ''
  periodStatistics.value = null

  try {
    const result = await getMigraineAttackStatistics({
      fromDate: range.from,
      toDate: range.to,
    })

    if (request !== periodRequestId) return

    periodStatistics.value = result
  } catch (e) {
    if (request !== periodRequestId) return

    periodError.value =
      e instanceof Error ? e.message : 'Не удалось загрузить статистику за период.'
  } finally {
    if (request === periodRequestId) {
      periodLoading.value = false
    }
  }
}

function reloadPeriod(): void {
  if (selectedPeriod.value === 'allTime') {
    void loadAllTimeStatistics()
    return
  }

  if (periodRange.value) {
    void loadPeriodStatistics(periodRange.value)
  }
}

watch(
  [selectedPeriod, periodRange],
  ([preset, range]) => {
    if (preset === 'allTime') {
      periodRequestId++
      periodError.value = ''

      if (allTimeStatistics.value) {
        periodStatistics.value = allTimeStatistics.value
        periodLoading.value = false
      } else if (totalLoading.value) {
        periodStatistics.value = null
        periodLoading.value = true
      } else {
        periodStatistics.value = null
        void loadAllTimeStatistics()
      }

      return
    }

    if (!range) {
      periodRequestId++
      periodStatistics.value = null
      periodLoading.value = false
      periodError.value = 'Укажите обе даты. Дата начала не должна быть позже даты окончания.'
      return
    }

    void loadPeriodStatistics(range)
  },
  { immediate: true },
)

onMounted(() => {
  void loadAllTimeStatistics()
})

onBeforeUnmount(() => {
  periodRequestId++
  allTimeRequestId++
})

const metricCards = computed(() => {
  const stats = periodStatistics.value
  const hasAttacks = stats !== null && stats.attackCount > 0
  const cards: { label: string; value: string; caption: string }[] = []

  if (selectedPeriod.value !== 'allTime') {
    cards.push({
      label: 'Всего приступов',
      value: totalLoading.value
        ? '…'
        : allTimeStatistics.value
          ? String(allTimeStatistics.value.attackCount)
          : '—',
      caption: 'За всё время',
    })
  }

  cards.push(
    {
      label: selectedPeriod.value === 'allTime' ? 'Всего приступов' : 'Приступы за период',
      value: stats ? String(stats.attackCount) : '—',
      caption: selectedPeriod.value === 'allTime' ? 'За всё время' : 'Выбранный период',
    },
    {
      label: 'Дни с мигренью',
      value: stats ? String(stats.migraineDaysCount) : '—',
      caption: 'Календарные дни',
    },
    {
      label: 'Средняя интенсивность',
      value: hasAttacks && stats ? stats.averageIntensity.toFixed(1) + '/10' : '—',
      caption: 'По шкале от 1 до 10',
    },
    {
      label: 'Минимальная интенсивность',
      value:
        hasAttacks && stats && stats.minIntensity !== null ? String(stats.minIntensity) + '/10' : '—',
      caption: 'Самый слабый приступ',
    },
    {
      label: 'Максимальная интенсивность',
      value:
        hasAttacks && stats && stats.maxIntensity !== null ? String(stats.maxIntensity) + '/10' : '—',
      caption: 'Самый сильный приступ',
    },
    {
      label: 'Средняя продолжительность',
      value: hasAttacks && stats ? formatDuration(stats.averageDurationMinutes) : '—',
      caption: 'По точному времени',
    },
    {
      label: 'Максимальная продолжительность',
      value: hasAttacks && stats ? formatDuration(stats.maxDurationMinutes) : '—',
      caption: 'Самый длительный приступ',
    },
  )

  return cards
})

function buildChartBuckets(
  from: string,
  to: string,
  trend: MigraineAttackDailyTrendItem[],
): ChartBucket[] {
  const span = dayDifference(from, to) + 1

  const ranges: { from: string; to: string; label: string }[] = []

  if (span <= 45) {
    for (let current = from; current <= to; current = addDays(current, 1)) {
      ranges.push({
        from: current,
        to: current,
        label: shortDate(current),
      })
    }
  } else if (span <= 150) {
    for (let current = from; current <= to;) {
      const endCandidate = addDays(current, 6)
      const end = endCandidate > to ? to : endCandidate

      ranges.push({
        from: current,
        to: end,
        label: `${shortDate(current)}–${shortDate(end)}`,
      })

      current = addDays(end, 1)
    }
  } else {
    const showYear = span > 365
    let current = monthStart(from)

    while (current <= to) {
      const nextMonth = addMonths(current, 1)
      const monthEnd = addDays(nextMonth, -1)

      const bucketFrom = current < from ? from : current
      const bucketTo = monthEnd > to ? to : monthEnd

      ranges.push({
        from: bucketFrom,
        to: bucketTo,
        label: formatMonth(current, showYear),
      })

      current = nextMonth
    }
  }

  return ranges.map((range) => {
    const items = trend.filter((item) => item.date >= range.from && item.date <= range.to)

    const attackCount = items.reduce((sum, item) => sum + item.attackCount, 0)

    const averageIntensity =
      attackCount > 0
        ? items.reduce((sum, item) => sum + item.averageIntensity * item.attackCount, 0) /
          attackCount
        : null

    const knownDurationCount = items.reduce((sum, item) => sum + item.knownDurationAttackCount, 0)

    const averageDurationMinutes =
      knownDurationCount > 0
        ? items.reduce(
            (sum, item) => sum + (item.averageDurationMinutes ?? 0) * item.knownDurationAttackCount,
            0,
          ) / knownDurationCount
        : null

    return {
      ...range,
      attackCount,
      averageIntensity,
      averageDurationMinutes,
    }
  })
}

const chartRange = computed<PeriodRange | null>(() => {
  if (selectedPeriod.value !== 'allTime') {
    return periodRange.value
  }

  const firstAttackDate = allTimeStatistics.value?.dailyTrend[0]?.date

  if (!firstAttackDate) {
    return null
  }

  return {
    from: firstAttackDate,
    to: today,
  }
})

const chartBuckets = computed(() => {
  const range = chartRange.value
  const stats = periodStatistics.value

  if (!range || !stats) return []

  return buildChartBuckets(range.from, range.to, stats.dailyTrend)
})

const attackCountPoints = computed(() =>
  chartBuckets.value.map((bucket) => ({
    label: bucket.label,
    value: bucket.attackCount,
  })),
)

const intensityPoints = computed(() =>
  chartBuckets.value.map((bucket) => ({
    label: bucket.label,
    value: bucket.averageIntensity,
  })),
)

const durationPoints = computed(() =>
  chartBuckets.value.map((bucket) => ({
    label: bucket.label,
    value: bucket.averageDurationMinutes,
  })),
)

const symptomMaxCount = computed(() =>
  Math.max(1, ...(periodStatistics.value?.symptoms.map((item) => item.count) ?? [])),
)

const triggerMaxCount = computed(() =>
  Math.max(1, ...(periodStatistics.value?.triggers.map((item) => item.count) ?? [])),
)

const effectivenessTotals = computed<Record<MedicationEffectiveness, number>>(() => {
  const counts: Record<MedicationEffectiveness, number> = {
    NotAssessed: 0,
    Helped: 0,
    PartiallyHelped: 0,
    DidNotHelp: 0,
  }

  for (const item of periodStatistics.value?.medicationEffectiveness ?? []) {
    counts[item.effectiveness] += item.count
  }

  return counts
})

const assessedMedicationIntakes = computed(
  () =>
    effectivenessTotals.value.Helped +
    effectivenessTotals.value.PartiallyHelped +
    effectivenessTotals.value.DidNotHelp,
)

const positiveEffectRate = computed(() => {
  const assessed = assessedMedicationIntakes.value

  if (assessed === 0) return null

  return Math.round(
    ((effectivenessTotals.value.Helped + effectivenessTotals.value.PartiallyHelped) / assessed) *
      100,
  )
})

const medicationEffectivenessByMedication = computed<MedicationEffectivenessSummary[]>(() => {
  const groups = new Map<string, MedicationEffectivenessSummary>()

  for (const item of periodStatistics.value?.medicationEffectiveness ?? []) {
    let group = groups.get(item.medicationId)

    if (!group) {
      group = {
        medicationId: item.medicationId,
        medicationName: item.medicationName,
        counts: {
          NotAssessed: 0,
          Helped: 0,
          PartiallyHelped: 0,
          DidNotHelp: 0,
        },
        total: 0,
      }

      groups.set(item.medicationId, group)
    }

    group.counts[item.effectiveness] += item.count
    group.total += item.count
  }

  return [...groups.values()].sort(
    (a, b) => b.total - a.total || a.medicationName.localeCompare(b.medicationName, 'ru'),
  )
})

function intakeLabel(count: number): string {
  const lastTwoDigits = count % 100

  if (lastTwoDigits >= 11 && lastTwoDigits <= 14) {
    return `${count} приёмов`
  }

  switch (count % 10) {
    case 1:
      return `${count} приём`
    case 2:
    case 3:
    case 4:
      return `${count} приёма`
    default:
      return `${count} приёмов`
  }
}
</script>

<template>
  <div class="statistics-view">
    <section class="panel period-panel">
      <div class="period-heading">
        <div>
          <h2>Период анализа</h2>
          <p class="muted">{{ rangeLabel }}</p>
        </div>
      </div>

      <div class="period-options">
        <button
          v-for="option in periodOptions"
          :key="option.value"
          type="button"
          :class="{ active: selectedPeriod === option.value }"
          :aria-pressed="selectedPeriod === option.value"
          @click="selectedPeriod = option.value"
        >
          {{ option.label }}
        </button>
      </div>

      <div v-if="selectedPeriod === 'custom'" class="custom-period">
        <label>
          <span>Начало периода</span>
          <input v-model="customFromDate" type="date" :max="today" />
        </label>

        <label>
          <span>Конец периода</span>
          <input v-model="customToDate" type="date" :min="customFromDate" :max="today" />
        </label>
      </div>
    </section>

    <p v-if="totalError && selectedPeriod !== 'allTime'" class="error" role="alert">
      Не удалось загрузить общее количество приступов за всё время.
      {{ totalError }}
      <button type="button" class="secondary" @click="loadAllTimeStatistics">
        Повторить
      </button>
    </p>

    <p
      v-if="periodError || (selectedPeriod === 'allTime' && totalError)"
      class="error"
      role="alert"
    >
      {{ selectedPeriod === 'allTime' ? totalError : periodError }}
      <button type="button" class="secondary" @click="reloadPeriod">Повторить</button>
    </p>

    <p v-else-if="periodLoading" class="muted loading-message" role="status">
      Загружаем статистику…
    </p>

    <template v-else-if="periodStatistics">
      <section class="metrics-grid">
        <article v-for="metric in metricCards" :key="metric.label" class="metric-card">
          <span>{{ metric.label }}</span>
          <strong>{{ metric.value }}</strong>
          <small>{{ metric.caption }}</small>
        </article>
      </section>

      <p v-if="periodStatistics.unknownDurationAttackCount > 0" class="muted small duration-note">
        Точная продолжительность известна для
        {{ periodStatistics.knownDurationAttackCount }} приступов. Для
        {{ periodStatistics.unknownDurationAttackCount }} приступов точные временные границы
        отсутствуют, поэтому они не учитываются при расчёте продолжительности.
      </p>

      <div class="charts-grid">
        <StatisticsLineChart
          class="chart-wide"
          title="Количество приступов"
          :description="selectedPeriod === 'allTime'
            ? 'Количество приступов по временным интервалам за всю историю.'
            : 'Количество приступов по временным интервалам, сгруппированное по дате начала.'"
          :empty-message="selectedPeriod === 'allTime'
            ? 'За всё время недостаточно данных для графика.'
            : 'За выбранный период недостаточно данных для графика.'"
          unit="count"
          :points="attackCountPoints"
        />

        <StatisticsLineChart
          title="Изменение интенсивности"
          :description="selectedPeriod === 'allTime'
            ? 'Средняя интенсивность приступов в каждом временном интервале за всю историю.'
            : 'Средняя интенсивность приступов в каждом временном интервале.'"
          :empty-message="selectedPeriod === 'allTime'
            ? 'За всё время недостаточно данных для графика.'
            : 'За выбранный период недостаточно данных для графика.'"
          unit="intensity"
          :points="intensityPoints"
        />

        <StatisticsLineChart
          title="Продолжительность приступов"
          :description="selectedPeriod === 'allTime'
            ? 'Средняя точная продолжительность приступов с известным временем начала и окончания за всю историю.'
            : 'Средняя точная продолжительность приступов с известным временем начала и окончания.'"
          :empty-message="selectedPeriod === 'allTime'
            ? 'За всё время недостаточно данных для графика.'
            : 'За выбранный период недостаточно данных для графика.'"
          unit="duration"
          :points="durationPoints"
        />
      </div>

      <p class="muted small chart-note">
        {{ selectedPeriod === 'allTime'
          ? 'Сводные показатели учитывают всю историю зарегистрированных приступов. Графики группируют приступы по дате их начала.'
          : 'Сводные показатели учитывают приступы, пересекающие выбранный период. Временные графики группируют приступы по дате их начала. Поэтому количество на графике может отличаться от общего количества приступов за период.'
        }}
      </p>

      <div class="breakdown-grid">
        <section class="panel breakdown-panel">
          <h2>Наиболее частые симптомы</h2>

          <p v-if="!periodStatistics.symptoms.length" class="muted empty-message">
            {{ selectedPeriod === 'allTime'
              ? 'За всё время симптомы не зарегистрированы.'
              : 'За выбранный период симптомы не зарегистрированы.'
            }}
          </p>

          <div v-for="item in periodStatistics.symptoms" :key="item.id" class="bar-row">
            <div class="bar-heading">
              <span>{{ getSymptomLabel(item.name) }}</span>
              <strong>{{ item.count }}</strong>
            </div>

            <div class="horizontal-bar">
              <i
                :style="{
                  width: `${(item.count / symptomMaxCount) * 100}%`,
                }"
              />
            </div>
          </div>
        </section>

        <section class="panel breakdown-panel">
          <h2>Предполагаемые триггеры</h2>

          <p v-if="!periodStatistics.triggers.length" class="muted empty-message">
            {{ selectedPeriod === 'allTime'
              ? 'За всё время триггеры не зарегистрированы.'
              : 'За выбранный период триггеры не зарегистрированы.'
            }}
          </p>

          <div v-for="item in periodStatistics.triggers" :key="item.id" class="bar-row">
            <div class="bar-heading">
              <span>{{ getTriggerLabel(item.name) }}</span>
              <strong>{{ item.count }}</strong>
            </div>

            <div class="horizontal-bar trigger-bar">
              <i
                :style="{
                  width: `${(item.count / triggerMaxCount) * 100}%`,
                }"
              />
            </div>
          </div>
        </section>
      </div>

      <section class="panel effectiveness-panel">
        <div class="effectiveness-heading">
          <div>
            <h2>Эффективность препаратов</h2>
            <p class="muted small">
              {{ selectedPeriod === 'allTime'
                ? 'Субъективная оценка результатов отдельных приёмов препаратов за всё время.'
                : 'Субъективная оценка результатов отдельных приёмов препаратов за выбранный период.'
              }}
            </p>
          </div>
        </div>

        <p v-if="!medicationEffectivenessByMedication.length" class="muted empty-message">
          {{ selectedPeriod === 'allTime'
            ? 'За всё время нет записей о приёме препаратов.'
            : 'За выбранный период нет записей о приёме препаратов.'
          }}
        </p>

        <div v-else>
          <div class="effectiveness-summary">
            <div
              v-for="status in effectivenessStatuses"
              :key="status.value"
              class="effectiveness-stat"
              :class="`is-${status.tone}`"
            >
              <strong>{{ effectivenessTotals[status.value] }}</strong>
              <span>{{ status.label }}</span>
            </div>
          </div>

          <div class="effectiveness-rate">
            <div>
              <strong>Положительный эффект</strong>
              <span>
                Доля приёмов, когда препарат помог полностью или частично. Неоценённые приёмы
                исключены из расчёта.
              </span>
            </div>

            <strong class="effectiveness-rate-value">
              {{ positiveEffectRate === null ? '—' : `${positiveEffectRate}%` }}
            </strong>
          </div>

          <div class="medication-effectiveness-list">
            <div
              v-for="medication in medicationEffectivenessByMedication"
              :key="medication.medicationId"
              class="medication-effectiveness-item"
            >
              <div class="medication-effectiveness-heading">
                <strong>{{ medication.medicationName }}</strong>
                <span>{{ intakeLabel(medication.total) }}</span>
              </div>

              <div
                class="effectiveness-bar"
                role="img"
                :aria-label="`Распределение результатов приёма препарата ${medication.medicationName}`"
              >
                <span
                  v-for="status in effectivenessStatuses"
                  :key="status.value"
                  class="effectiveness-segment"
                  :class="`segment-${status.tone}`"
                  :style="{
                    width: `${(medication.counts[status.value] / medication.total) * 100}%`,
                  }"
                />
              </div>

              <div class="effectiveness-counts">
                <span
                  v-for="status in effectivenessStatuses"
                  :key="status.value"
                  :class="`count-${status.tone}`"
                >
                  <i />
                  {{ status.shortLabel }}: {{ medication.counts[status.value] }}
                </span>
              </div>
            </div>
          </div>
        </div>

        <p class="muted small medication-note">
          {{ selectedPeriod === 'allTime'
            ? 'Эффективность учитывается для каждого приёма отдельно. В режиме «Всё время» учитываются все зарегистрированные приёмы, в том числе старые записи без календарной даты.'
            : 'Эффективность учитывается для каждого приёма отдельно. Приёмы без известной календарной даты не включаются в статистику выбранного периода.'
          }}
        </p>
      </section>
    </template>
  </div>
</template>

<style scoped>
.statistics-view {
  display: grid;
  gap: 18px;
  max-width: 1100px;
  margin: 0 auto;
}

.panel {
  min-width: 0;
  padding: 24px;
  border: 1px solid var(--md-border);
  border-radius: 24px;
  background: var(--md-card);
  box-shadow: 0 5px 20px #4b2c7010;
}

.panel h2 {
  margin: 0 0 15px;
  color: var(--md-dark);
  font-size: 19px;
  letter-spacing: -0.4px;
}

.muted {
  color: var(--md-muted);
  margin: 6px 0;
}

.small {
  font-size: 12px;
  line-height: 1.5;
}

.period-heading {
  margin-bottom: 16px;
}

.period-options {
  display: flex;
  flex-wrap: wrap;
  gap: 9px;
}

.period-options button {
  padding: 10px 17px;
  border: 1px solid var(--md-border);
  border-radius: 12px;
  background: var(--md-card);
  color: var(--md-dark);
  font-size: 13px;
  font-weight: 600;
  cursor: pointer;
  transition:
    background 0.18s ease,
    border-color 0.18s ease;
}

.period-options button:hover {
  border-color: #b58dd8;
  background: #f4e9fb;
}

.period-options button.active {
  border-color: var(--md-primary);
  background: var(--md-primary);
  color: white;
}

.custom-period {
  display: flex;
  flex-wrap: wrap;
  gap: 16px;
  margin-top: 20px;
}

.custom-period label {
  display: grid;
  gap: 7px;
  color: var(--md-muted);
  font-size: 12px;
}

.custom-period input {
  min-height: 42px;
  padding: 8px 11px;
  border: 1px solid var(--md-border);
  border-radius: 10px;
  background: var(--md-card);
  color: var(--md-dark);
  font: inherit;
}

.metrics-grid {
  display: grid;
  grid-template-columns: repeat(4, minmax(0, 1fr));
  gap: 13px;
}

.metric-card {
  display: grid;
  align-content: start;
  gap: 8px;
  min-width: 0;
  padding: 18px;
  border: 1px solid var(--md-border);
  border-radius: 18px;
  background: var(--md-card);
}

.metric-card span {
  color: var(--md-muted);
  font-size: 12px;
  line-height: 1.4;
}

.metric-card strong {
  color: var(--md-dark);
  font-size: clamp(22px, 2.5vw, 29px);
  line-height: 1.2;
  overflow-wrap: anywhere;
}

.metric-card small {
  color: var(--md-muted);
  font-size: 11px;
}

.duration-note,
.chart-note,
.medication-note {
  padding: 0 3px;
}

.charts-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 16px;
}

.chart-wide {
  grid-column: 1 / -1;
}

.breakdown-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 16px;
}

.breakdown-panel {
  min-width: 0;
}

.bar-row {
  margin-top: 19px;
}

.bar-heading {
  display: flex;
  justify-content: space-between;
  align-items: baseline;
  gap: 12px;
  margin-bottom: 7px;
  font-size: 13px;
}

.bar-heading span {
  color: var(--md-dark);
  overflow-wrap: anywhere;
}

.bar-heading strong {
  flex-shrink: 0;
  color: var(--md-dark);
}

.horizontal-bar {
  height: 9px;
  overflow: hidden;
  border-radius: 20px;
  background: #efe7f4;
}

.horizontal-bar i {
  display: block;
  height: 100%;
  border-radius: inherit;
  background: #9769c5;
  transition: width 0.25s ease;
}

.trigger-bar i {
  background: #65a69a;
}

.empty-message {
  margin: 18px 0 5px;
  font-size: 13px;
}

.effectiveness-heading {
  margin-bottom: 18px;
}

.effectiveness-heading h2 {
  margin-bottom: 5px;
}

.effectiveness-summary {
  display: grid;
  grid-template-columns: repeat(4, minmax(0, 1fr));
  gap: 12px;
  margin: 20px 0;
}

.effectiveness-stat {
  display: grid;
  align-content: center;
  gap: 5px;
  min-width: 0;
  padding: 15px;
  border: 1px solid var(--md-border);
  border-radius: 16px;
  background: var(--md-card);
}

.effectiveness-stat strong {
  font-size: 25px;
  line-height: 1.15;
}

.effectiveness-stat span {
  color: var(--md-muted);
  font-size: 12px;
}

.effectiveness-stat.is-helped strong {
  color: #418b68;
}

.effectiveness-stat.is-partial strong {
  color: #a67b2f;
}

.effectiveness-stat.is-no-help strong {
  color: #b85b65;
}

.effectiveness-stat.is-not-assessed strong {
  color: var(--md-muted);
}

.effectiveness-rate {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 18px;
  margin: 4px 0 24px;
  padding: 15px 17px;
  border-radius: 15px;
  background: var(--md-soft);
}

.effectiveness-rate > div {
  display: grid;
  gap: 4px;
}

.effectiveness-rate > div strong {
  color: var(--md-dark);
  font-size: 14px;
}

.effectiveness-rate > div span {
  color: var(--md-muted);
  font-size: 12px;
  line-height: 1.45;
}

.effectiveness-rate-value {
  flex-shrink: 0;
  color: var(--md-primary);
  font-size: 25px;
}

.medication-effectiveness-list {
  display: grid;
  gap: 22px;
}

.medication-effectiveness-item {
  min-width: 0;
}

.medication-effectiveness-heading {
  display: flex;
  align-items: baseline;
  justify-content: space-between;
  gap: 12px;
  margin-bottom: 9px;
}

.medication-effectiveness-heading strong {
  min-width: 0;
  color: var(--md-dark);
  font-size: 14px;
  overflow-wrap: anywhere;
}

.medication-effectiveness-heading span {
  flex-shrink: 0;
  color: var(--md-muted);
  font-size: 12px;
}

.effectiveness-bar {
  display: flex;
  width: 100%;
  height: 12px;
  overflow: hidden;
  border-radius: 999px;
  background: var(--md-soft);
}

.effectiveness-segment {
  display: block;
  flex: 0 0 auto;
  height: 100%;
}

.segment-helped,
.count-helped i {
  background: #55a981;
}

.segment-partial,
.count-partial i {
  background: #d9b66d;
}

.segment-no-help,
.count-no-help i {
  background: #d77c83;
}

.segment-not-assessed,
.count-not-assessed i {
  background: #b9b2c4;
}

.effectiveness-counts {
  display: flex;
  flex-wrap: wrap;
  gap: 8px 15px;
  margin-top: 9px;
}

.effectiveness-counts span {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  color: var(--md-muted);
  font-size: 11px;
}

.effectiveness-counts i {
  width: 7px;
  height: 7px;
  flex: 0 0 7px;
  border-radius: 50%;
}

.loading-message {
  padding: 20px 5px;
}

.error {
  padding: 13px 15px;
  border-radius: 12px;
  background: #fce9ed;
  color: #892d45;
  font-size: 13px;
  line-height: 1.5;
}

.secondary {
  margin-left: 8px;
  padding: 7px 12px;
  border: 1px solid var(--md-border);
  border-radius: 10px;
  background: white;
  color: var(--md-primary);
  font-weight: 600;
  cursor: pointer;
}

@media (max-width: 900px) {
  .metrics-grid {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
}

@media (max-width: 700px) {
  .charts-grid,
  .breakdown-grid {
    grid-template-columns: 1fr;
  }

  .chart-wide {
    grid-column: auto;
  }

  .effectiveness-summary {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }

  .panel {
    padding: 18px;
    border-radius: 20px;
  }
}

@media (max-width: 420px) {
  .metrics-grid {
    gap: 9px;
  }

  .metric-card {
    padding: 13px;
  }

  .metric-card strong {
    font-size: 22px;
  }

  .period-options button {
    padding: 9px 12px;
  }

  .effectiveness-rate {
    align-items: flex-start;
  }
}

@media (prefers-reduced-motion: reduce) {
  .period-options button,
  .horizontal-bar i {
    transition: none;
  }
}
</style>
