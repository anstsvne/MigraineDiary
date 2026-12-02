<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'

import { useRoute } from 'vue-router'

import {
  getMigraineAttackCalendar,
  getMigraineAttackStatistics,
  getMigraineAttacks,
} from '@/api/migraineAttacks'
import { getVitalMeasurements } from '@/api/vitalMeasurements'

import type {
  MedicationEffectiveness,
  MigraineAttack,
  MigraineAttackCalendarDay,
  MigraineAttackStatistics,
  PainLocation,
} from '@/types/migraineAttack'
import type { BodyPosition, VitalMeasurement } from '@/types/vitalMeasurement'

import MigraineAttackDialog from '@/components/diary/MigraineAttackDialog.vue'

import { getSymptomLabel } from '@/utils/referenceLabels'

import DiaryIcon from '@/components/diary/DiaryIcon.vue'


const route = useRoute()

const view = computed(() =>
  route.query.view === 'calendar'
    ? 'calendar'
    : route.query.view === 'statistics'
      ? 'statistics'
      : 'today',
)

const weekdays = ['Пн', 'Вт', 'Ср', 'Чт', 'Пт', 'Сб', 'Вс']

const locations: { value: PainLocation; label: string }[] = [
  { value: 'LeftSide', label: 'Левая сторона' },
  { value: 'RightSide', label: 'Правая сторона' },

  { value: 'BothSides', label: 'Обе стороны' },
  { value: 'Forehead', label: 'Лоб' },

  { value: 'Temples', label: 'Виски' },
  { value: 'Occiput', label: 'Затылок' },
  { value: 'Other', label: 'Другое' },
]

function dateKey(date: Date) {
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`
}

function parseDay(day: string) {
  return new Date(`${day}T00:00:00`)
}

function addDays(day: string, amount: number) {
  const d = parseDay(day)
  d.setDate(d.getDate() + amount)
  return dateKey(d)
}

function monthStart(day: string) {
  return `${day.slice(0, 7)}-01`
}

function shiftMonth(day: string, delta: number) {
  const d = parseDay(monthStart(day))
  d.setMonth(d.getMonth() + delta)
  return dateKey(d)
}

function dateLabel(day: string) {
  return parseDay(day).toLocaleDateString('ru-RU', { day: 'numeric', month: 'long' })
}

function monthLabel(day: string) {
  const s = parseDay(day)
    .toLocaleDateString('ru-RU', { month: 'long', year: 'numeric' })
    .replace(/\s?г\.$/, '')
  return s.charAt(0).toUpperCase() + s.slice(1)
}

function cells(day: string) {
  const first = monthStart(day)
  const offset = (parseDay(first).getDay() + 6) % 7
  const last = addDays(shiftMonth(first, 1), -1)
  const count = Number(last.slice(-2))
  return Array.from({ length: Math.ceil((count + offset) / 7) * 7 }, (_, i) =>
    i < offset || i >= offset + count ? null : addDays(first, i - offset),
  )
}

const today = ref(dateKey(new Date()))

const selected = ref(today.value)

const month = ref(monthStart(today.value))

const attacks = ref<MigraineAttack[]>([])
const calendarDays = ref<MigraineAttackCalendarDay[]>([])
const monthMeasurements = ref<VitalMeasurement[]>([])

const loading = ref(true)
const error = ref('')
const calendarLoading = ref(false)
const calendarError = ref('')
const measurementsLoading = ref(false)
const measurementsError = ref('')

let generation = 0
let calendarGeneration = 0
let measurementsGeneration = 0
let medicationStatisticsGeneration = 0

async function loadAttacks(fromDate: string, toDate: string): Promise<void> {
  const request = ++generation
  loading.value = true
  error.value = ''
  attacks.value = []

  try {
    const result: MigraineAttack[] = []
    let page = 1

    while (true) {
      const data = await getMigraineAttacks({ fromDate, toDate, page, pageSize: 100 })
      if (request !== generation) return

      result.push(...data.items)
      if (page >= data.totalPages) break
      page++
    }

    if (request === generation) {
      attacks.value = [...new Map(result.map((attack) => [attack.id, attack])).values()]
    }
  } catch (e) {
    if (request === generation) {
      attacks.value = []
      error.value = e instanceof Error ? e.message : 'Не удалось загрузить приступы.'
    }
  } finally {
    if (request === generation) loading.value = false
  }
}

async function loadCalendar(): Promise<void> {
  const request = ++calendarGeneration
  const requestedMonth = month.value
  const from = requestedMonth
  const to = addDays(shiftMonth(requestedMonth, 1), -1)

  calendarLoading.value = true
  calendarError.value = ''
  calendarDays.value = []

  try {
    const result = await getMigraineAttackCalendar(from, to)
    if (request !== calendarGeneration) return
    calendarDays.value = result.days
  } catch (e) {
    if (request !== calendarGeneration) return
    calendarError.value =
      e instanceof Error ? e.message : 'Не удалось загрузить отметки календаря.'
  } finally {
    if (request === calendarGeneration) calendarLoading.value = false
  }
}

async function loadMonthMeasurements(): Promise<void> {
  const request = ++measurementsGeneration
  const requestedMonth = month.value

  // Границы строятся в локальном часовом поясе браузера, затем передаются
  // серверу как DateTimeOffset. Это сохраняет правильные календарные сутки.
  const from = parseDay(requestedMonth)
  const to = parseDay(shiftMonth(requestedMonth, 1))
  const lastDay = addDays(shiftMonth(requestedMonth, 1), -1)

  measurementsLoading.value = true
  measurementsError.value = ''
  monthMeasurements.value = []

  try {
    const result: VitalMeasurement[] = []
    let page = 1

    while (true) {
      const data = await getVitalMeasurements({
        from: from.toISOString(),
        to: to.toISOString(),
        page,
        pageSize: 100,
      })
      if (request !== measurementsGeneration) return

      result.push(...data.items)
      if (page >= data.totalPages) break
      page++
    }

    if (request === measurementsGeneration) {
      // Верхняя граница API включительная. Убираем возможную запись ровно
      // в полночь первого дня следующего месяца.
      monthMeasurements.value = [
        ...new Map(
          result
            .filter((measurement) => {
              const day = dateKey(new Date(measurement.measuredAt))
              return day >= requestedMonth && day <= lastDay
            })
            .map((measurement) => [measurement.id, measurement]),
        ).values(),
      ]
    }
  } catch (e) {
    if (request !== measurementsGeneration) return
    measurementsError.value =
      e instanceof Error ? e.message : 'Не удалось загрузить измерения за месяц.'
  } finally {
    if (request === measurementsGeneration) measurementsLoading.value = false
  }
}

function reloadCurrentAttacks(): void {
  if (view.value === 'today') {
    void loadAttacks(weekStart.value, addDays(weekStart.value, 6))
    return
  }

  if (view.value === 'calendar') {
    void loadAttacks(selected.value, selected.value)
    return
  }

  void loadAttacks(month.value, addDays(shiftMonth(month.value, 1), -1))
}

onBeforeUnmount(() => {
  generation++
  calendarGeneration++
  measurementsGeneration++
  medicationStatisticsGeneration++
  if (noticeTimeout !== null) clearTimeout(noticeTimeout)
})

function attackStartDate(a: MigraineAttack) {
  return a.startDate || (a.startAt ? dateKey(new Date(a.startAt)) : '')
}

function attackEndDate(a: MigraineAttack) {
  return a.endDate || (a.endAt ? dateKey(new Date(a.endAt)) : attackStartDate(a))
}

function intersects(a: MigraineAttack, from: string, to: string) {
  const start = attackStartDate(a)
  const end = attackEndDate(a)

  // DateOnly в формате YYYY-MM-DD можно безопасно сравнивать как строки.
  return !!start && !!end && start <= to && end >= from
}

function dayAttacks(day: string) {
  return attacks.value.filter((a) => intersects(a, day, day))
}

const calendarDaysByDate = computed(
  () => new Map(calendarDays.value.map((calendarDay) => [calendarDay.date, calendarDay])),
)

function calendarAttackCount(day: string): number {
  return calendarDaysByDate.value.get(day)?.attackCount ?? 0
}

function calendarDayLevel(day: string): string {
  const max = calendarDaysByDate.value.get(day)?.maxIntensity ?? 0
  return max >= 7 ? 'high' : max >= 4 ? 'medium' : max >= 1 ? 'low' : ''
}

const measurementCountsByDay = computed(() => {
  const counts = new Map<string, number>()

  for (const measurement of monthMeasurements.value) {
    const day = dateKey(new Date(measurement.measuredAt))
    counts.set(day, (counts.get(day) ?? 0) + 1)
  }

  return counts
})

function dayMeasurementCount(day: string): number {
  return measurementCountsByDay.value.get(day) ?? 0
}

const chosenMeasurements = computed(() =>
  monthMeasurements.value.filter(
    (measurement) => dateKey(new Date(measurement.measuredAt)) === selected.value,
  ),
)

function bodyPositionLabel(position: BodyPosition | null): string {
  if (position === 'Sitting') return 'Сидя'
  if (position === 'Standing') return 'Стоя'
  if (position === 'Lying') return 'Лёжа'
  return 'Положение не указано'
}

function dayLevel(day: string) {
  const max = Math.max(0, ...dayAttacks(day).map((a) => a.intensity))
  return max >= 7 ? 'high' : max >= 4 ? 'medium' : max >= 1 ? 'low' : ''
}

function selectDay(day: string) {
  selected.value = day
  month.value = monthStart(day)
}

function changeMonth(delta: number) {
  month.value = shiftMonth(month.value, delta)
  selected.value = month.value.slice(0, 7) === today.value.slice(0, 7) ? today.value : month.value
}

const weekStart = computed(() => addDays(today.value, -((parseDay(today.value).getDay() + 6) % 7)))

const week = computed(() => Array.from({ length: 7 }, (_, i) => addDays(weekStart.value, i)))

const weekAttacks = computed(() =>
  attacks.value.filter((a) => intersects(a, weekStart.value, addDays(weekStart.value, 6))),
)

const monthAttacks = computed(() =>
  attacks.value.filter((a) => intersects(a, month.value, addDays(shiftMonth(month.value, 1), -1))),
)

const chosenAttacks = computed(() => dayAttacks(selected.value))

const monthDays = computed(
  () =>
    cells(month.value)
      .filter((d): d is string => d !== null)
      .filter((d) => dayAttacks(d).length > 0).length,
)

function duration(min: number) {
  const rounded = Math.round(min)
  return rounded < 60
    ? `${rounded} мин`
    : `${Math.floor(rounded / 60)} ч${rounded % 60 ? ` ${rounded % 60} мин` : ''}`
}

function timeLabel(value: string) {
  return new Date(value).toLocaleTimeString('ru-RU', { hour: '2-digit', minute: '2-digit' })
}

function locationLabel(a: MigraineAttack) {
  return locations.find((l) => l.value === a.painLocation)?.label ?? a.painLocation
}

function attackPeriod(a: MigraineAttack) {
  const start = attackStartDate(a)
  const end = attackEndDate(a)

  if (!start) return 'Дата не указана'
  return start === end ? dateLabel(start) : `${dateLabel(start)} — ${dateLabel(end)}`
}

function attackTimeLabel(a: MigraineAttack) {
  const start = a.startAt ? timeLabel(a.startAt) : ''
  const end = a.endAt ? timeLabel(a.endAt) : ''

  if (start && end) return `${start} — ${end}`
  if (start) return `Начало: ${start}`
  if (end) return `Окончание: ${end}`
  return 'Время не указано'
}

function calendarDayCountLabel(days: number): string {
  const lastTwoDigits = days % 100
  if (lastTwoDigits >= 11 && lastTwoDigits <= 14) return `${days} дней`

  switch (days % 10) {
    case 1:
      return `${days} день`
    case 2:
    case 3:
    case 4:
      return `${days} дня`
    default:
      return `${days} дней`
  }
}

function attackDurationLabel(a: MigraineAttack) {
  const calendarDuration = `Календарная: ${calendarDayCountLabel(a.durationDays)}`

  return a.durationMinutes == null
    ? calendarDuration
    : `Точная: ${duration(a.durationMinutes)} · ${calendarDuration}`
}

function averageDuration(items: MigraineAttack[]) {
  const values = items
    .map((a) => a.durationMinutes)
    .filter((value): value is number => value != null && Number.isFinite(value))

  return values.length
    ? duration(values.reduce((sum, value) => sum + value, 0) / values.length)
    : '—'
}

const todayCount = computed(() => dayAttacks(today.value).length)
const todaySeverity = computed(() => dayLevel(today.value))

const monthAverage = computed(() =>
  monthAttacks.value.length
    ? (
        monthAttacks.value.reduce((sum, a) => sum + a.intensity, 0) / monthAttacks.value.length
      ).toFixed(1)
    : '—',
)

const monthDuration = computed(() => averageDuration(monthAttacks.value))

const symptomCounts = computed(() => {
  const map = new Map<string, number>()
  for (const a of monthAttacks.value)
    for (const s of a.symptoms) map.set(s.name, (map.get(s.name) ?? 0) + 1)
  return [...map.entries()].sort((a, b) => b[1] - a[1]).slice(0, 6)
})

type MedicationEffectivenessSummary = {
  medicationId: string
  medicationName: string
  counts: Record<MedicationEffectiveness, number>
  total: number
}

const effectivenessStatuses: {
  value: MedicationEffectiveness
  label: string
  shortLabel: string
  tone: string
}[] = [
  { value: 'Helped', label: 'Помог', shortLabel: 'Помог', tone: 'helped' },
  { value: 'PartiallyHelped', label: 'Помог частично', shortLabel: 'Частично', tone: 'partial' },
  { value: 'DidNotHelp', label: 'Не помог', shortLabel: 'Не помог', tone: 'no-help' },
  { value: 'NotAssessed', label: 'Не оценено', shortLabel: 'Не оценено', tone: 'not-assessed' },
]

const medicationStatistics = ref<MigraineAttackStatistics | null>(null)
const medicationStatisticsLoading = ref(false)
const medicationStatisticsError = ref('')

const effectivenessTotals = computed<Record<MedicationEffectiveness, number>>(() => {
  const counts: Record<MedicationEffectiveness, number> = {
    NotAssessed: 0,
    Helped: 0,
    PartiallyHelped: 0,
    DidNotHelp: 0,
  }
  for (const item of medicationStatistics.value?.medicationEffectiveness ?? []) {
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
  for (const item of medicationStatistics.value?.medicationEffectiveness ?? []) {
    let group = groups.get(item.medicationId)
    if (!group) {
      group = {
        medicationId: item.medicationId,
        medicationName: item.medicationName,
        counts: { NotAssessed: 0, Helped: 0, PartiallyHelped: 0, DidNotHelp: 0 },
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

function intakeLabel(count: number) {
  const lastTwoDigits = count % 100
  if (lastTwoDigits >= 11 && lastTwoDigits <= 14) return `${count} приёмов`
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

async function loadMedicationStatistics() {
  const request = ++medicationStatisticsGeneration
  const fromDate = month.value
  const toDate = addDays(shiftMonth(month.value, 1), -1)
  medicationStatisticsLoading.value = true
  medicationStatisticsError.value = ''

  try {
    const result = await getMigraineAttackStatistics({ fromDate, toDate })
    if (request !== medicationStatisticsGeneration) return
    medicationStatistics.value = result
  } catch (e) {
    if (request === medicationStatisticsGeneration) {
      medicationStatisticsError.value =
        e instanceof Error ? e.message : 'Не удалось загрузить эффективность препаратов.'
    }
  } finally {
    if (request === medicationStatisticsGeneration) medicationStatisticsLoading.value = false
  }
}

const quickDialog = ref<InstanceType<typeof MigraineAttackDialog> | null>(null)
const notice = ref('')
let noticeTimeout: ReturnType<typeof setTimeout> | null = null

function showNotice(message: string) {
  if (noticeTimeout !== null) clearTimeout(noticeTimeout)
  notice.value = message
  noticeTimeout = setTimeout(() => { notice.value = ''; noticeTimeout = null }, 4500)
}
async function openQuick() { await quickDialog.value?.open() }
async function onCreated(day: string) {
  const sameMonth = month.value === monthStart(day)
  const sameSelectedDay = selected.value === day

  selectDay(day)
  showNotice('Приступ сохранён.')

  // Если месяц или дата изменились, watchers обновят соответствующие данные.
  // При сохранении в уже выбранный день обновляем текущий экран явно.
  if (view.value === 'calendar' && sameMonth && sameSelectedDay) {
    await Promise.all([loadAttacks(day, day), loadCalendar(), loadMonthMeasurements()])
  } else if (view.value === 'today' && sameMonth) {
    await loadAttacks(weekStart.value, addDays(weekStart.value, 6))
  } else if (view.value === 'statistics' && sameMonth) {
    await Promise.all([
      loadAttacks(month.value, addDays(shiftMonth(month.value, 1), -1)),
      loadMedicationStatistics(),
    ])
  }
}
watch(
  [view, month],
  ([currentView]) => {
    if (currentView === 'today') {
      void loadAttacks(weekStart.value, addDays(weekStart.value, 6))
      return
    }

    if (currentView === 'calendar') {
      void loadCalendar()
      void loadMonthMeasurements()
      return
    }

    void loadAttacks(month.value, addDays(shiftMonth(month.value, 1), -1))
  },
  { immediate: true },
)

watch(
  [view, selected],
  ([currentView]) => {
    if (currentView === 'calendar') {
      void loadAttacks(selected.value, selected.value)
    }
  },
  { immediate: true },
)

watch(
  [view, month],
  () => {
    if (view.value !== 'statistics') {
      medicationStatisticsGeneration++
      medicationStatisticsLoading.value = false
      return
    }
    void loadMedicationStatistics()
  },
  { immediate: true },
)

watch(view, () => quickDialog.value?.close())
</script>

<template>
  <div class="diary-page">
    <div class="page-heading">
      <div>
        <p class="eyebrow">ЛИЧНЫЙ ДНЕВНИК</p>
        <h1>
          {{ view === 'today' ? 'Мой дневник' : view === 'calendar' ? 'Календарь' : 'Статистика' }}
        </h1>
        <p class="muted">
          {{
            view === 'today'
              ? 'Отслеживайте своё самочувствие'
              : view === 'calendar'
                ? 'История наблюдений по дням'
                : 'Ваши записи за выбранный месяц'
          }}
        </p>
      </div>
    </div>

    <p v-if="notice" class="notice" role="status" aria-live="polite">{{ notice }}</p>

    <div v-if="error" class="error" role="alert">
      {{ error }} <button class="secondary" @click="reloadCurrentAttacks">Повторить</button>
    </div>

    <p v-if="loading" class="muted" role="status">Загрузка записей…</p>

    <div v-if="view === 'today'" class="today-grid">
      <section class="hero panel">
        <div class="ring" :class="todaySeverity">
          <div class="ring-inner">
            <span class="muted">Сегодня, {{ dateLabel(today) }}</span
            ><DiaryIcon name="brain" :size="50" />
            <h2>
              {{
                loading
                  ? 'Загрузка…'
                  : error
                    ? 'Данные недоступны'
                    : todayCount
                      ? 'Есть записи'
                      : 'Нет записей'
              }}
            </h2>
            <p v-if="!loading && !error" class="muted">
              {{ todayCount ? `Приступов: ${todayCount}` : 'Самочувствие ещё не отмечено' }}
            </p>
          </div>
        </div>

        <button type="button" class="primary big" @click="openQuick">
          <DiaryIcon name="plus" /> Отметить приступ
        </button>

        <div class="week-grid">
          <button
            v-for="(day, i) in week"
            :key="day"
            class="week-day"
            :class="{ current: day === selected }"
            :aria-pressed="day === selected"
            @click="selectDay(day)"
          >
            <span>{{ weekdays[i] }}</span
            ><strong>{{ Number(day.slice(-2)) }}</strong
            ><i :class="['dot', !loading && !error ? dayLevel(day) : '']" />
          </button>
        </div>

        <RouterLink class="subtle-link" to="/dashboard?view=calendar"
          >Открыть календарь <DiaryIcon name="right" :size="16"
        /></RouterLink>
      </section>

      <div class="side-stack">
        <section class="panel summary">
          <h2>Эта неделя</h2>
          <div class="metrics">
            <div>
              <DiaryIcon name="brain" /><strong>{{
                loading || error ? '—' : weekAttacks.length
              }}</strong
              ><span>Приступы</span>
            </div>
            <div>
              <DiaryIcon name="clock" /><strong>{{
                loading || error ? '—' : averageDuration(weekAttacks)
              }}</strong
              ><span>Средняя длительность</span>
            </div>
            <div>
              <DiaryIcon name="chart" /><strong>{{
                loading || error || !weekAttacks.length
                  ? '—'
                  : Math.max(...weekAttacks.map((a) => a.intensity)) + '/10'
              }}</strong
              ><span>Макс. боль</span>
            </div>
          </div>
          <p class="muted small">
            Учитываются приступы, пересекающие неделю. Средняя длительность считается только для
            записей с обоими точными временами.
          </p>
        </section>

        <section class="panel quick-links">
          <RouterLink to="/dashboard?view=statistics"
            ><DiaryIcon name="chart" /> Статистика <DiaryIcon name="right" /></RouterLink
          ><RouterLink to="/migraine-attacks"
            ><DiaryIcon name="history" /> История приступов <DiaryIcon name="right"
          /></RouterLink>
        </section>

        <section class="panel">
          <h2>{{ dateLabel(selected) }}</h2>
          <p v-if="!loading && !error && !chosenAttacks.length" class="muted">
            За эту дату нет записей.
          </p>
          <RouterLink
            v-for="a in chosenAttacks"
            :key="a.id"
            class="attack-row"
            :to="{ name: 'migraine-attack-details', params: { id: a.id } }"
            ><DiaryIcon name="brain" />
            <div>
              <strong>{{ a.intensity }}/10 · {{ locationLabel(a) }}</strong
              ><small
                >{{ attackPeriod(a) }} · {{ attackTimeLabel(a) }} ·
                {{ attackDurationLabel(a) }}</small
              >
            </div>
            <DiaryIcon name="right" :size="18"
          /></RouterLink>
        </section>
      </div>
    </div>

    <div v-else class="calendar-layout">
      <section v-if="view === 'calendar'" class="panel calendar-panel">
        <div class="month-heading">
          <button class="icon-button" aria-label="Предыдущий месяц" @click="changeMonth(-1)">
            <DiaryIcon name="left" />
          </button>
          <h2>{{ monthLabel(month) }}</h2>
          <button class="icon-button" aria-label="Следующий месяц" @click="changeMonth(1)">
            <DiaryIcon name="right" />
          </button>
        </div>

        <p v-if="calendarLoading" class="muted small" role="status">
          Загрузка отметок календаря…
        </p>
        <p v-else-if="calendarError" class="error" role="alert">
          {{ calendarError }}
          <button class="secondary" type="button" @click="loadCalendar">Повторить</button>
        </p>

        <div class="month-grid">
          <span v-for="d in weekdays" :key="d" class="weekday">{{ d }}</span
          ><template v-for="(day, i) in cells(month)" :key="i"
            ><button
              v-if="day"
              class="calendar-day"
              :class="[
                !calendarLoading && !calendarError ? calendarDayLevel(day) : '',
                { 'selected-day': selected === day, 'today-day': today === day },
              ]"
              :aria-label="`${dateLabel(day)}, приступов: ${calendarAttackCount(day)}, измерений: ${dayMeasurementCount(day)}`"
              :aria-pressed="selected === day"
              @click="selectDay(day)"
            >
              <span>{{ Number(day.slice(-2)) }}</span
              ><small v-if="calendarAttackCount(day) > 1 && !calendarLoading && !calendarError">{{
                calendarAttackCount(day)
              }}</small
              ><small
                v-if="dayMeasurementCount(day) > 0 && !measurementsLoading"
                class="measurement-count"
                :title="`Измерений давления и пульса: ${dayMeasurementCount(day)}`"
                >{{ dayMeasurementCount(day) }}</small
              ></button
            ><span v-else
          /></template>
        </div>

        <div class="legend">
          <span><i class="dot low" />1–3</span><span><i class="dot medium" />4–6</span
          ><span><i class="dot high" />7–10</span><span>Максимальная боль за день</span>
          <span><i class="measurement-dot" />Количество измерений</span>
        </div>
      </section>

      <section v-if="view === 'calendar'" class="panel day-panel">
        <h2>{{ dateLabel(selected) }}</h2>

        <div class="day-record-group">
          <h3>Приступы</h3>
          <p v-if="loading" class="muted" role="status">Загрузка приступов…</p>
          <p v-else-if="!error && !chosenAttacks.length" class="muted">
            Нет приступов за выбранный день.
          </p>
          <RouterLink
            v-for="a in chosenAttacks"
            :key="a.id"
            class="attack-row"
            :to="{ name: 'migraine-attack-details', params: { id: a.id } }"
          >
            <DiaryIcon name="brain" />
            <div>
              <strong>{{ a.intensity }}/10 · {{ locationLabel(a) }}</strong>
              <small
                >{{ attackPeriod(a) }} · {{ attackTimeLabel(a) }} ·
                {{ attackDurationLabel(a) }}</small
              >
            </div>
            <DiaryIcon name="right" :size="18" />
          </RouterLink>
          <button v-if="selected <= today" type="button" class="primary big" @click="openQuick">
            <DiaryIcon name="plus" /> Отметить приступ
          </button>
        </div>

        <div class="day-record-group">
          <h3>Давление и пульс</h3>
          <p v-if="measurementsLoading" class="muted" role="status">
            Загрузка измерений…
          </p>
          <p v-else-if="measurementsError" class="error" role="alert">
            {{ measurementsError }}
            <button class="secondary" type="button" @click="loadMonthMeasurements">
              Повторить
            </button>
          </p>
          <p v-else-if="!chosenMeasurements.length" class="muted">
            Нет измерений за выбранный день.
          </p>
          <RouterLink
            v-for="measurement in chosenMeasurements"
            :key="measurement.id"
            class="attack-row"
            :to="{ name: 'vital-measurements', query: { edit: measurement.id } }"
          >
            <DiaryIcon name="pulse" />
            <div>
              <strong>
                АД {{ measurement.systolicPressure }}/{{ measurement.diastolicPressure }}
                мм рт. ст. · Пульс {{ measurement.pulse }}
              </strong>
              <small>
                {{ timeLabel(measurement.measuredAt) }} ·
                {{ bodyPositionLabel(measurement.bodyPosition) }}
              </small>
            </div>
            <DiaryIcon name="right" :size="18" />
          </RouterLink>
        </div>
      </section>

      <section v-if="view === 'statistics'" class="panel statistics-panel">
        <div class="month-heading">
          <button class="icon-button" aria-label="Предыдущий месяц" @click="changeMonth(-1)">
            <DiaryIcon name="left" />
          </button>
          <h2>{{ monthLabel(month) }}</h2>
          <button class="icon-button" aria-label="Следующий месяц" @click="changeMonth(1)">
            <DiaryIcon name="right" />
          </button>
        </div>
        <div class="metrics stats">
          <div>
            <DiaryIcon name="brain" /><strong>{{
              loading || error ? '—' : monthAttacks.length
            }}</strong
            ><span>Приступы</span>
          </div>
          <div>
            <DiaryIcon name="calendar" /><strong>{{ loading || error ? '—' : monthDays }}</strong
            ><span>Дни с мигренью</span>
          </div>
          <div>
            <DiaryIcon name="chart" /><strong>{{ loading || error ? '—' : monthAverage }}</strong
            ><span>Средняя боль</span>
          </div>
          <div>
            <DiaryIcon name="clock" /><strong>{{ loading || error ? '—' : monthDuration }}</strong
            ><span>Средняя длительность</span>
          </div>
        </div>
        <p class="muted small">
          Приступы, пересекающие выбранный месяц. Средняя длительность учитывает только записи с
          обоими точными временами.
        </p>
        <h2>Частые симптомы</h2>
        <p v-if="!loading && !error && !symptomCounts.length" class="muted">
          Нет данных о симптомах.
        </p>
        <div
          v-for="[name, count] in loading || error ? [] : symptomCounts"
          :key="name"
          class="symptom-stat"
        >
          <div>
            <span>{{ getSymptomLabel(name) }}</span
            ><strong>{{ count }}</strong>
          </div>
          <div class="bar">
            <i :style="{ width: `${(count / Math.max(1, monthAttacks.length)) * 100}%` }" />
          </div>
        </div>
      </section>

      <section v-if="view === 'statistics'" class="panel effectiveness-panel">
        <div class="effectiveness-heading">
          <div>
            <h2>Эффективность препаратов</h2>
            <p class="muted small">
              Результаты приёмов препаратов за {{ monthLabel(month).toLowerCase() }}.
            </p>
          </div>
        </div>

        <p v-if="medicationStatisticsLoading" class="muted" role="status">
          Загрузка статистики эффективности…
        </p>

        <div v-else-if="medicationStatisticsError" class="error" role="alert">
          {{ medicationStatisticsError }}
          <button type="button" class="secondary" @click="loadMedicationStatistics">
            Повторить
          </button>
        </div>

        <p v-else-if="!medicationEffectivenessByMedication.length" class="muted effectiveness-empty">
          За выбранный месяц нет записей о приёме препаратов.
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
                исключены.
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
                  :class="`effectiveness-segment segment-${status.tone}`"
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
      </section>
    </div>

    <MigraineAttackDialog
      ref="quickDialog"
      mode="create"
      :initial-date="selected"
      :initial-context="view"
      @saved="onCreated"
    />
  </div>
</template>

<style scoped>
.diary-page {
  max-width: 1100px;
  margin: auto;
}
.page-heading {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 20px;
  margin-bottom: 25px;
}
.page-heading h1 {
  font-size: clamp(28px, 4vw, 40px);
  letter-spacing: -1.3px;
  margin: 3px 0;
}
.eyebrow {
  font-size: 11px;
  font-weight: 750;
  letter-spacing: 1.5px;
  color: var(--md-primary);
  margin: 0;
}
.muted {
  color: var(--md-muted);
  margin: 6px 0;
}
.small {
  font-size: 12px;
}
.center {
  text-align: center;
}
.panel {
  background: var(--md-card);
  border: 1px solid var(--md-border);
  border-radius: 24px;
  padding: 24px;
  box-shadow: 0 5px 20px #4b2c7010;
  min-width: 0;
}
.panel h2 {
  font-size: 19px;
  margin: 0 0 15px;
  letter-spacing: -0.4px;
}
.today-grid {
  display: grid;
  grid-template-columns: minmax(0, 1.1fr) minmax(0, 1fr);
  gap: 20px;
  align-items: start;
}
.side-stack {
  display: grid;
  gap: 16px;
}
.hero {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 20px;
  padding: 30px 25px;
  background: linear-gradient(155deg, #f3e7fb, #fffdfd 72%);
}
.ring {
  width: min(100%, 275px);
  aspect-ratio: 1;
  border: 10px solid #e7d3f4;
  border-top-color: #ad84da;
  border-right-color: #d4b6ed;
  border-radius: 50%;
  display: grid;
  place-items: center;
}
.ring.low {
  border-top-color: #dbc4ee;
  border-right-color: #ead9f7;
}
.ring.medium {
  border-top-color: #b782d8;
  border-right-color: #d6b0e9;
}
.ring.high {
  border-top-color: #8051b7;
  border-right-color: #aa7dd0;
}
.ring-inner {
  text-align: center;
  display: grid;
  justify-items: center;
  gap: 6px;
  padding: 12px;
}
.ring-inner svg {
  color: var(--md-primary);
}
.ring-inner h2 {
  margin: 0;
  font-size: 25px;
}
.ring-inner p,
.ring-inner span {
  font-size: 13px;
  margin: 0;
}
.primary {
  border: 0;
  border-radius: 999px;
  background: linear-gradient(100deg, #9c70cd, #7548ad);
  color: #fff;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  gap: 9px;
  font-weight: 650;
  padding: 12px 20px;
  min-height: 46px;
}
.primary.big {
  width: 100%;
  margin-top: 12px;
}
.header-add {
  max-width: 100%;
}
.week-grid {
  display: grid;
  grid-template-columns: repeat(7, minmax(0, 1fr));
  width: 100%;
  gap: 4px;
}
.week-day {
  border: 0;
  background: transparent;
  display: grid;
  justify-items: center;
  gap: 5px;
  border-radius: 15px;
  padding: 8px 2px;
  color: var(--md-muted);
  font-size: 12px;
}
.week-day strong {
  font-size: 16px;
  color: var(--md-dark);
}
.week-day.current {
  background: var(--md-soft);
  color: var(--md-primary);
}
.week-day.current strong {
  color: var(--md-primary);
}
.dot {
  display: inline-block;
  width: 8px;
  height: 8px;
  border-radius: 50%;
  background: transparent;
}
.dot.low,
.calendar-day.low {
  background: #ecdcf6;
}
.dot.medium,
.calendar-day.medium {
  background: #cfaae9;
  color: #38224e;
}
.dot.high,
.calendar-day.high {
  background: #8051b7;
  color: white;
}
.subtle-link {
  color: var(--md-primary) !important;
  text-decoration: none;
  font-size: 13px;
  display: flex;
  align-items: center;
  gap: 3px;
}
.metrics {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  text-align: center;
  gap: 8px;
}
.metrics > div {
  display: grid;
  justify-items: center;
  align-content: start;
  gap: 5px;
  border-right: 1px solid var(--md-border);
  padding: 3px 4px;
}
.metrics > div:last-child {
  border: 0;
}
.metrics svg,
.quick-links svg,
.attack-row > svg {
  color: var(--md-primary);
}
.metrics strong {
  font-size: 20px;
  line-height: 1.3;
}
.metrics span {
  font-size: 11px;
  color: var(--md-muted);
}
.quick-links {
  padding: 8px 20px;
}
.quick-links a,
.attack-row {
  display: flex;
  align-items: center;
  gap: 13px;
  text-decoration: none;
  padding: 14px 0;
  border-bottom: 1px solid var(--md-border);
  font-size: 14px;
}
.quick-links a:last-child,
.attack-row:last-child {
  border-bottom: 0;
}
.quick-links a svg:last-child,
.attack-row > svg:last-child {
  margin-left: auto;
  flex-shrink: 0;
}
.attack-row > div {
  min-width: 0;
}
.attack-row small {
  display: block;
  color: var(--md-muted);
  font-size: 12px;
  margin-top: 3px;
}
.calendar-layout {
  display: grid;
  grid-template-columns: minmax(0, 1.25fr) minmax(0, 1fr);
  gap: 20px;
  align-items: start;
}
.month-heading {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 8px;
  margin-bottom: 16px;
}
.month-heading h2 {
  margin: 0;
  font-size: 18px;
  text-align: center;
}
.icon-button {
  border: 0;
  background: transparent;
  color: var(--md-primary);
  display: grid;
  place-items: center;
  width: 40px;
  height: 40px;
  border-radius: 50%;
  flex-shrink: 0;
}
.icon-button:hover {
  background: var(--md-soft);
}
.month-grid {
  display: grid;
  grid-template-columns: repeat(7, minmax(0, 1fr));
  gap: 7px;
  justify-items: center;
  align-items: center;
}
.weekday {
  color: var(--md-muted);
  font-size: 12px;
  margin-bottom: 5px;
}
.calendar-day {
  border: 2px solid transparent;
  position: relative;
  background: transparent;
  color: var(--md-dark);
  width: 100%;
  max-width: 49px;
  aspect-ratio: 1;
  border-radius: 50%;
  display: grid;
  place-items: center;
  padding: 0;
  font-weight: 600;
  font-size: 15px;
}
.calendar-day:hover {
  border-color: #b497d5;
}
.calendar-day.today-day {
  box-shadow: 0 0 0 1px #ae8bce;
}
.calendar-day.selected-day {
  border-color: var(--md-dark);
}
.calendar-day small {
  position: absolute;
  right: 0;
  bottom: 0;
  background: white;
  color: var(--md-dark);
  border-radius: 10px;
  padding: 0 3px;
  font-size: 9px;
}
.calendar-day .measurement-count {
  left: 0;
  right: auto;
  background: #e2f2ef;
  color: #236a61;
  border: 1px solid white;
}
.measurement-dot {
  display: inline-block;
  width: 8px;
  height: 8px;
  border-radius: 50%;
  background: #4b9b91;
}
.day-record-group + .day-record-group {
  margin-top: 18px;
  padding-top: 14px;
  border-top: 1px solid var(--md-border);
}
.day-record-group h3 {
  margin: 0 0 4px;
  font-size: 15px;
}
.legend {
  display: flex;
  gap: 10px;
  flex-wrap: wrap;
  align-items: center;
  justify-content: center;
  color: var(--md-muted);
  font-size: 11px;
  margin-top: 20px;
}
.legend span {
  display: flex;
  gap: 4px;
  align-items: center;
}
.legend .dot {
  width: 13px;
  height: 13px;
}
.statistics-panel {
  grid-column: 1/-1;
}
.metrics.stats {
  grid-template-columns: repeat(4, minmax(0, 1fr));
  margin: 24px 0;
}
.statistics-panel > h2 {
  margin-top: 28px;
}
.symptom-stat {
  margin: 15px 0;
}
.symptom-stat > div:first-child {
  display: flex;
  justify-content: space-between;
  gap: 10px;
  font-size: 14px;
}
.bar {
  background: #efe7f4;
  height: 8px;
  border-radius: 8px;
  overflow: hidden;
  margin-top: 5px;
}
.bar i {
  display: block;
  height: 100%;
  background: #9769c5;
}
.effectiveness-panel {
  grid-column: 1 / -1;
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
.effectiveness-stat.is-helped strong { color: #418b68; }
.effectiveness-stat.is-partial strong { color: #a67b2f; }
.effectiveness-stat.is-no-help strong { color: #b85b65; }
.effectiveness-stat.is-not-assessed strong { color: var(--md-muted); }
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
.effectiveness-rate .effectiveness-rate-value {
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
.segment-helped, .count-helped i { background: #55a981; }
.segment-partial, .count-partial i { background: #d9b66d; }
.segment-no-help, .count-no-help i { background: #d77c83; }
.segment-not-assessed, .count-not-assessed i { background: #b9b2c4; }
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
.effectiveness-empty {
  padding: 12px 0 4px;
}

.notice,
.error {
  padding: 12px 15px;
  border-radius: 12px;
  margin: 12px 0;
  white-space: pre-line;
}
.notice {
  background: #ece4f7;
  color: #50357b;
}
.error {
  background: #fce9ed;
  color: #892d45;
}
.secondary {
  border: 1px solid var(--md-border);
  border-radius: 12px;
  color: var(--md-primary);
  background: white;
  padding: 10px 14px;
  font-weight: 600;
}
@media (max-width: 950px) {
  .today-grid,
  .calendar-layout {
    grid-template-columns: 1fr;
  }
  .hero {
    max-width: 100%;
  }
}
@media (max-width: 800px) {
  .page-heading {
    margin-bottom: 16px;
    flex-wrap: wrap;
  }
  .header-add {
    max-width: 100%;
  }
  .panel {
    padding: 18px;
    border-radius: 20px;
  }
  .hero {
    padding: 24px 18px;
  }
  .ring {
    width: min(100%, 245px);
  }
  .metrics.stats {
    grid-template-columns: repeat(2, minmax(0, 1fr));
    row-gap: 20px;
  }
  .metrics.stats > div:nth-child(2) {
    border: 0;
  }
  .month-grid {
    gap: 5px;
  }
  .page-heading h1 {
    font-size: 30px;
  }
}

/* Явная подсветка интерактивных элементов: мышь, клавиатура и клавиатурный фокус. */
.primary,
.week-day,
.calendar-day,
.icon-button,
.quick-links a,
.attack-row,
.subtle-link,
.secondary { cursor: pointer; }
.primary, .week-day, .calendar-day, .icon-button,
.quick-links a, .attack-row, .subtle-link, .secondary {
  transition: background .18s ease, color .18s ease, border-color .18s ease,
    box-shadow .18s ease, transform .18s ease;
}
.primary:hover:not(:disabled) { filter: brightness(1.07); box-shadow: 0 9px 22px #7548ad33; transform: translateY(-1px); }
.week-day:hover, .week-day:focus-visible { background: #eee0fa; box-shadow: inset 0 0 0 1px #c7a4e3; }
.week-day.current:hover { background: #e6d1f6; }
.calendar-day:hover:not(:disabled), .calendar-day:focus-visible {
  border-color: #a171cc; box-shadow: 0 0 0 3px #caa8e860; transform: scale(1.06);
}
.icon-button:hover:not(:disabled) { background: #eee0fa; transform: scale(1.06); }
.quick-links a:hover, .quick-links a:focus-visible,
.attack-row:hover, .attack-row:focus-visible {
  background: #f4e9fb; color: #663699; border-radius: 13px; padding-left: 12px; padding-right: 9px;
}
.subtle-link:hover, .subtle-link:focus-visible { color: #5d2f94 !important; text-decoration: underline; transform: translateY(-1px); }
.secondary:hover:not(:disabled) { border-color: #b58dd8; background: #f4e9fb; }
.diary-page :is(button, a):focus-visible { outline: 3px solid #9161c8; outline-offset: 3px; }
@media (prefers-reduced-motion: reduce) {
  .primary, .week-day, .calendar-day, .icon-button, .quick-links a, .attack-row, .subtle-link, .secondary { transition: none; }
  .primary:hover:not(:disabled), .calendar-day:hover:not(:disabled), .icon-button:hover:not(:disabled),
  .subtle-link:hover { transform: none; }
}
</style>
