<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'

import { useRoute } from 'vue-router'

import { getMigraineAttacks } from '@/api/migraineAttacks'

import type {
  MigraineAttack,
  PainLocation,
} from '@/types/migraineAttack'

import MigraineAttackDialog from '@/components/diary/MigraineAttackDialog.vue'

import { getSymptomLabel } from '@/utils/referenceLabels'

import DiaryIcon from '@/components/diary/DiaryIcon.vue'


// API поддерживает записи только по датам: время и длительность могут отсутствовать.
type MigraineAttackWithOptionalTime = Omit<
  MigraineAttack,
  'startAt' | 'endAt' | 'durationMinutes'
> & {
  startDate: string
  endDate: string
  startAt: string | null
  endAt: string | null
  durationMinutes: number | null
}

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

const attacks = ref<MigraineAttackWithOptionalTime[]>([])

const loading = ref(true)

const error = ref('')

let generation = 0

async function loadAttacks() {
  const request = ++generation

  loading.value = true
  error.value = ''

  try {
    // Загружаем всю историю: приступ может пересекать границу месяца,

    // поэтому календарь учитывает диапазон StartDate–EndDate целиком.

    const result: MigraineAttackWithOptionalTime[] = []

    let page = 1

    while (true) {
      const data = await getMigraineAttacks({ page, pageSize: 100 })

      if (request !== generation) return

      result.push(...(data.items as unknown as MigraineAttackWithOptionalTime[]))

      if (page >= data.totalPages) break

      page++
    }

    attacks.value = [...new Map(result.map((a) => [a.id, a])).values()]
  } catch (e) {
    if (request === generation)
      error.value = e instanceof Error ? e.message : 'Не удалось загрузить дневник.'
  } finally {
    if (request === generation) loading.value = false
  }
}

onMounted(loadAttacks)

onBeforeUnmount(() => {
  generation++
  if (noticeTimeout !== null) clearTimeout(noticeTimeout)
})

function attackStartDate(a: MigraineAttackWithOptionalTime) {
  return a.startDate || (a.startAt ? dateKey(new Date(a.startAt)) : '')
}

function attackEndDate(a: MigraineAttackWithOptionalTime) {
  return a.endDate || (a.endAt ? dateKey(new Date(a.endAt)) : attackStartDate(a))
}

function intersects(a: MigraineAttackWithOptionalTime, from: string, to: string) {
  const start = attackStartDate(a)
  const end = attackEndDate(a)

  // DateOnly в формате YYYY-MM-DD можно безопасно сравнивать как строки.
  return !!start && !!end && start <= to && end >= from
}

function dayAttacks(day: string) {
  return attacks.value.filter((a) => intersects(a, day, day))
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

function locationLabel(a: MigraineAttackWithOptionalTime) {
  return locations.find((l) => l.value === a.painLocation)?.label ?? a.painLocation
}

function attackPeriod(a: MigraineAttackWithOptionalTime) {
  const start = attackStartDate(a)
  const end = attackEndDate(a)

  if (!start) return 'Дата не указана'
  return start === end ? dateLabel(start) : `${dateLabel(start)} — ${dateLabel(end)}`
}

function attackTimeLabel(a: MigraineAttackWithOptionalTime) {
  const start = a.startAt ? timeLabel(a.startAt) : ''
  const end = a.endAt ? timeLabel(a.endAt) : ''

  if (start && end) return `${start} — ${end}`
  if (start) return `Начало: ${start}`
  if (end) return `Окончание: ${end}`
  return 'Время не указано'
}

function attackDurationLabel(a: MigraineAttackWithOptionalTime) {
  return a.durationMinutes == null ? 'Длительность не рассчитана' : duration(a.durationMinutes)
}

function averageDuration(items: MigraineAttackWithOptionalTime[]) {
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
  selectDay(day)
  showNotice('Приступ сохранён.')
  await loadAttacks()
}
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
      {{ error }} <button class="secondary" @click="loadAttacks">Повторить</button>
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

        <div class="month-grid">
          <span v-for="d in weekdays" :key="d" class="weekday">{{ d }}</span
          ><template v-for="(day, i) in cells(month)" :key="i"
            ><button
              v-if="day"
              class="calendar-day"
              :class="[
                !loading && !error ? dayLevel(day) : '',
                { 'selected-day': selected === day, 'today-day': today === day },
              ]"
              :aria-label="`${dateLabel(day)}, записей: ${dayAttacks(day).length}`"
              :aria-pressed="selected === day"
              @click="selectDay(day)"
            >
              <span>{{ Number(day.slice(-2)) }}</span
              ><small v-if="dayAttacks(day).length > 1 && !loading && !error">{{
                dayAttacks(day).length
              }}</small></button
            ><span v-else
          /></template>
        </div>

        <div class="legend">
          <span><i class="dot low" />1–3</span><span><i class="dot medium" />4–6</span
          ><span><i class="dot high" />7–10</span><span>Максимальная боль за день</span>
        </div>
      </section>

      <section v-if="view === 'calendar'" class="panel day-panel">
        <h2>{{ dateLabel(selected) }}</h2>
        <p v-if="!loading && !error && !chosenAttacks.length" class="muted">
          Нет записей за выбранный день.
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
