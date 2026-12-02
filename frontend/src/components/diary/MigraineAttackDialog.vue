<script setup lang="ts">
import { computed, nextTick, ref } from 'vue'

import { createMigraineAttack, updateMigraineAttack } from '@/api/migraineAttacks'
import AttackRelatedFields from '@/components/attacks/AttackRelatedFields.vue'
import DiaryIcon from '@/components/diary/DiaryIcon.vue'
import PainLocationIcon from '@/components/diary/PainLocationIcon.vue'

import type {
  MigraineAttack,
  PainLocation,
  SaveMigraineAttackRequest,
  AttackSymptomRequest,
  AttackTriggerRequest,
  AttackMedicationRequest,
} from '@/types/migraineAttack'

// Единое окно создания и редактирования использует актуальную модель API.

const props = withDefaults(defineProps<{
  mode?: 'create' | 'edit'
  attack?: MigraineAttack | null
  initialDate?: string
  initialContext?: 'calendar' | 'today' | 'statistics'
}>(), { mode: 'create', attack: null, initialDate: '', initialContext: 'today' })
const emit = defineEmits<{
  (event: 'saved', startDate: string): void
  (event: 'closed'): void
}>()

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

function dateKey(date: Date): string {
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`
}
function parseDay(day: string): Date { return new Date(`${day}T00:00:00`) }
function addDays(day: string, delta: number): string {
  const date = parseDay(day)
  date.setDate(date.getDate() + delta)
  return dateKey(date)
}
function monthStart(day: string): string { return `${day.slice(0, 7)}-01` }
function shiftMonth(day: string, delta: number): string {
  const date = parseDay(monthStart(day))
  date.setMonth(date.getMonth() + delta)
  return dateKey(date)
}
function dateLabel(day: string): string {
  return parseDay(day).toLocaleDateString('ru-RU', { day: 'numeric', month: 'long' })
}
function monthLabel(day: string): string {
  const label = parseDay(day).toLocaleDateString('ru-RU', { month: 'long', year: 'numeric' }).replace(/\s?г\.$/, '')
  return label.charAt(0).toUpperCase() + label.slice(1)
}
function cells(month: string): (string | null)[] {
  const first = monthStart(month)
  const offset = (parseDay(first).getDay() + 6) % 7
  const days = Number(addDays(shiftMonth(first, 1), -1).slice(-2))
  return Array.from({ length: Math.ceil((days + offset) / 7) * 7 }, (_, i) =>
    i < offset || i >= days + offset ? null : addDays(first, i - offset),
  )
}
function timeInput(timestamp: string | null | undefined): string {
  if (!timestamp) return ''
  const d = new Date(timestamp)
  if (!Number.isFinite(d.getTime())) return ''
  return `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`
}
function normalizeDay(day: string | null | undefined, timestamp: string | null | undefined): string {
  if (day && /^\d{4}-\d{2}-\d{2}$/.test(day)) return day
  return timestamp ? dateKey(new Date(timestamp)) : ''
}

const dialog = ref<HTMLDialogElement | null>(null)
const step = ref(1)
const today = ref(dateKey(new Date()))
const pickerMonth = ref(monthStart(today.value))
const startDay = ref('')
const endDay = ref('')
const prefilled = ref(false)
const intensity = ref<number | null>(null)
const location = ref<PainLocation | ''>('')
const startTime = ref('')
const endTime = ref('')
const symptoms = ref<AttackSymptomRequest[]>([])
const triggers = ref<AttackTriggerRequest[]>([])
const medications = ref<AttackMedicationRequest[]>([])
const notes = ref('')
const painDescription = ref('')
const expanded = ref(false)
const saving = ref(false)
const formError = ref('')
let opener: HTMLElement | null = null

const pickerEnd = computed(() => endDay.value || startDay.value)
const canSave = computed(() => !!startDay.value && intensity.value !== null && !!location.value)

function isPicked(day: string): boolean {
  return !!startDay.value && day >= startDay.value && day <= pickerEnd.value
}
function pick(day: string): void {
  if (day > today.value) return
  // Первое нажатие заменяет предложенные/сохранённые даты, второе выбирает конец диапазона.
  if (prefilled.value) {
    startDay.value = day
    endDay.value = ''
    prefilled.value = false
    return
  }
  if (!startDay.value || endDay.value) {
    startDay.value = day
    endDay.value = ''
    return
  }
  if (day < startDay.value) {
    endDay.value = startDay.value
    startDay.value = day
  } else {
    endDay.value = day
  }
}

async function open(): Promise<void> {
  if (dialog.value?.open || saving.value) return
  opener = document.activeElement instanceof HTMLElement ? document.activeElement : null
  today.value = dateKey(new Date())
  const source = props.mode === 'edit' ? props.attack : null
  const suggested = props.initialDate && props.initialDate <= today.value
    ? props.initialDate : today.value
  // У существующего приступа даты известны: сразу открываем характеристики.
  step.value = source ? 2 : 1
  startDay.value = source ? normalizeDay(source.startDate, source.startAt) : (props.initialContext === 'calendar' ? suggested : '')
  endDay.value = source ? normalizeDay(source.endDate, source.endAt) : ''
  if (endDay.value === startDay.value) endDay.value = ''
  pickerMonth.value = monthStart(startDay.value || suggested)
  prefilled.value = Boolean(source) || props.initialContext === 'calendar'
  intensity.value = source?.intensity ?? null
  location.value = source?.painLocation ?? ''
  startTime.value = timeInput(source?.startAt)
  endTime.value = timeInput(source?.endAt)
  symptoms.value = source?.symptoms.map(s => ({ symptomId: s.symptomId, description: s.description })) ?? []
  triggers.value = source?.triggers.map(t => ({ triggerId: t.triggerId, description: t.description })) ?? []
  medications.value = source?.medications.map(m => ({
    id: m.id,
    medicationId: m.medicationId,
    dosage: m.dosage,
    takenDate: m.takenDate ?? (pickerEnd.value === startDay.value ? startDay.value : null),
    takenAt: m.takenAt,
    effectiveness: m.effectiveness,
  })) ?? []
  notes.value = source?.notes ?? ''
  painDescription.value = source?.painLocationDescription ?? ''
  // При редактировании ранее внесённые дополнительные данные сразу доступны пользователю.
  expanded.value = Boolean(source && (source.symptoms.length || source.triggers.length || source.medications.length || source.notes || source.painLocationDescription))
  formError.value = ''
  await nextTick()
  dialog.value?.showModal()
}
function close(): void {
  if (!saving.value) dialog.value?.close()
}
function onCancel(event: Event): void {
  if (saving.value) event.preventDefault()
}
function onClose(): void {
  opener?.focus()
  opener = null
  emit('closed')
}
async function goNext(): Promise<void> {
  if (!startDay.value) return
  step.value = 2
  formError.value = ''
  await nextTick()
  dialog.value?.scrollTo(0, 0)
}
async function goBack(): Promise<void> {
  step.value = 1
  formError.value = ''
  await nextTick()
  dialog.value?.scrollTo(0, 0)
}

async function save(): Promise<void> {
  if (saving.value) return
  formError.value = ''
  if (!startDay.value || !pickerEnd.value || intensity.value === null ||
      !Number.isInteger(intensity.value) || intensity.value < 1 || intensity.value > 10 || !location.value) {
    formError.value = 'Укажите дату, интенсивность и локализацию боли.'
    return
  }
  const hasInvalidMedicationDate = medications.value.some(
    (medication) =>
      !medication.takenDate ||
      medication.takenDate < startDay.value ||
      medication.takenDate > pickerEnd.value,
  )
  if (hasInvalidMedicationDate) {
    formError.value = 'Укажите дату каждого приёма препарата в пределах периода приступа.'
    return
  }

  const start = startTime.value ? new Date(`${startDay.value}T${startTime.value}`) : null
  const end = endTime.value ? new Date(`${pickerEnd.value}T${endTime.value}`) : null
  if ((start && !Number.isFinite(start.getTime())) || (end && !Number.isFinite(end.getTime()))) {
    formError.value = 'Проверьте указанное время.'
    return
  }
  if (start && end && end.getTime() < start.getTime()) {
    formError.value = 'Окончание должно быть не раньше начала.'
    return
  }
  const data: SaveMigraineAttackRequest = {
    startDate: startDay.value,
    endDate: pickerEnd.value,
    startAt: start ? start.toISOString() : null,
    endAt: end ? end.toISOString() : null,
    intensity: intensity.value,
    painLocation: location.value,
    painLocationDescription: painDescription.value.trim() || null,
    notes: notes.value.trim() || null,
    symptoms: symptoms.value.map(s => ({ symptomId: s.symptomId, description: s.description?.trim() || null })),
    triggers: triggers.value.map(t => ({ triggerId: t.triggerId, description: t.description?.trim() || null })),
    medications: medications.value.map(m => ({
      id: m.id ?? null,
      medicationId: m.medicationId,
      dosage: m.dosage?.trim() || null,
      takenDate: m.takenDate || null,
      takenAt: m.takenAt || null,
      effectiveness: m.effectiveness ?? null,
    })),
  }
  if (props.mode === 'edit' && !props.attack) {
    formError.value = 'Не удалось определить запись для редактирования.'
    return
  }
  saving.value = true
  try {
    // Сохраняем прежний формат запроса, включая необязательное точное время.
    if (props.mode === 'edit' && props.attack) {
      await updateMigraineAttack(props.attack.id, data)
    } else {
      await createMigraineAttack(data)
    }
    dialog.value?.close()
    emit('saved', startDay.value)
  } catch (error) {
    formError.value = error instanceof Error ? error.message : 'Не удалось сохранить приступ.'
  } finally {
    saving.value = false
  }
}

defineExpose({ open, close, isOpen: () => Boolean(dialog.value?.open) })
</script>

<template>
  <dialog ref="dialog" class="migraine-editor-dialog" aria-labelledby="migraine-editor-title"
    @close="onClose" @cancel="onCancel">
    <div class="editor-header">
      <button class="icon-button" type="button" :disabled="saving"
        :aria-label="props.mode === 'edit'
          ? (step === 1 ? 'Вернуться к характеристикам' : 'Закрыть окно')
          : (step === 1 ? 'Закрыть окно' : 'Назад к датам')"
        @click="props.mode === 'edit'
          ? (step === 1 ? goNext() : close())
          : (step === 1 ? close() : goBack())">
        <DiaryIcon :name="props.mode === 'edit'
          ? (step === 1 ? 'left' : 'close')
          : (step === 1 ? 'close' : 'left')" />
      </button>
      <h2 id="migraine-editor-title">
        {{ props.mode === 'edit'
          ? (step === 1 ? 'Изменить даты' : 'Редактировать приступ')
          : (step === 1 ? 'Отметить приступ' : 'Характеристики приступа') }}
      </h2>
      <span class="step-label">{{ props.mode === 'edit' ? 'Правка' : `${step}/2` }}</span>
    </div>

    <div v-if="step === 1" class="editor-body">
      <p class="muted center">Выберите день или начало и конец одного продолжительного приступа.</p>
      <div class="month-heading">
        <button class="icon-button" type="button" aria-label="Предыдущий месяц"
          @click="pickerMonth = shiftMonth(pickerMonth, -1)"><DiaryIcon name="left" /></button>
        <h2>{{ monthLabel(pickerMonth) }}</h2>
        <button class="icon-button" type="button" aria-label="Следующий месяц"
          :disabled="pickerMonth >= monthStart(today)" @click="pickerMonth = shiftMonth(pickerMonth, 1)">
          <DiaryIcon name="right" />
        </button>
      </div>
      <div class="month-grid">
        <span v-for="dayName in weekdays" :key="dayName" class="weekday">{{ dayName }}</span>
        <template v-for="(day, index) in cells(pickerMonth)" :key="index">
          <button v-if="day" type="button" class="calendar-day pick-day"
            :class="{ picked: isPicked(day), 'today-day': day === today }"
            :disabled="day > today" :aria-pressed="isPicked(day)" :aria-label="dateLabel(day)"
            @click="pick(day)">{{ Number(day.slice(-2)) }}</button>
          <span v-else></span>
        </template>
      </div>
      <p class="center muted selection-label">
        {{ startDay ? dateLabel(startDay) + (pickerEnd !== startDay ? ' — ' + dateLabel(pickerEnd) : '') : 'Дата ещё не выбрана' }}
      </p>
      <p v-if="prefilled" class="muted small center">
        {{ props.mode === 'edit' ? 'Нажмите на день, чтобы изменить сохранённые даты.' : 'Дата предложена из календаря. Первое нажатие заменит её.' }}
      </p>
      <p class="muted small center">Для отдельных приступов создавайте отдельные записи.</p>
      <button type="button" class="primary big" :disabled="!startDay" @click="goNext">{{ props.mode === 'edit' ? 'К характеристикам' : 'Далее' }}</button>
    </div>

    <form v-else class="editor-body" @submit.prevent="save">
      <div v-if="props.mode === 'edit'" class="edit-date-row">
        <span class="muted selection-label">
          {{ dateLabel(startDay) }}{{ pickerEnd !== startDay ? ' — ' + dateLabel(pickerEnd) : '' }}
        </span>
        <button class="edit-date-button" type="button" :disabled="saving" @click="goBack">
          <DiaryIcon name="calendar" /> Изменить даты
        </button>
      </div>
      <p v-else class="muted center selection-label">
        {{ dateLabel(startDay) }}{{ pickerEnd !== startDay ? ' — ' + dateLabel(pickerEnd) : '' }}
      </p>
      <fieldset :disabled="saving">
        <legend>Интенсивность боли *</legend>
        <div class="intensity-heading"><strong>{{ intensity === null ? 'Выберите' : `${intensity}/10` }}</strong></div>
        <div class="intensity-grid">
          <button v-for="n in 10" :key="n" type="button" :class="{ chosen: intensity === n }"
            :aria-pressed="intensity === n" @click="intensity = n">{{ n }}</button>
        </div>
        <div class="range-labels"><span>Слабая</span><span>Очень сильная</span></div>
      </fieldset>
      <fieldset :disabled="saving">
        <legend>Локализация боли *</legend>
        <div class="location-grid">
          <button v-for="item in locations" :key="item.value" type="button"
            :class="{ chosen: location === item.value }" :aria-pressed="location === item.value"
            @click="location = item.value">
            <PainLocationIcon :location="item.value" /><span>{{ item.label }}</span>
          </button>
        </div>
      </fieldset>
      <fieldset :disabled="saving">
        <legend>Время приступа (необязательно)</legend>
        <p class="small muted">Если точное время неизвестно, оставьте поля пустыми. Можно указать только одно время.</p>
        <div class="time-grid">
          <label>Начало · {{ dateLabel(startDay) }}<input v-model="startTime" type="time" /></label>
          <label>Конец · {{ dateLabel(pickerEnd) }}<input v-model="endTime" type="time" /></label>
        </div>
      </fieldset>
      <button type="button" class="secondary expand" :disabled="saving" :aria-expanded="expanded"
        @click="expanded = !expanded">{{ expanded ? 'Скрыть' : 'Добавить' }} дополнительные сведения</button>
      <div v-if="expanded" class="extra-fields">
        <label>Описание боли<textarea v-model="painDescription" maxlength="500" :disabled="saving" rows="2" /></label>
        <AttackRelatedFields v-model:symptoms="symptoms" v-model:triggers="triggers"
          v-model:medications="medications"
          :start-date="startDay" :end-date="pickerEnd" :disabled="saving" />
        <label>Заметки<textarea v-model="notes" maxlength="4000" :disabled="saving" rows="3" /></label>
      </div>
      <p v-if="formError" role="alert" class="error">{{ formError }}</p>
      <button class="primary big" type="submit" :disabled="saving || !canSave">
        {{ saving ? 'Сохранение…' : props.mode === 'edit' ? 'Сохранить изменения' : 'Сохранить приступ' }}
      </button>
    </form>
  </dialog>
</template>

<style scoped>
.migraine-editor-dialog {
  width: min(820px, calc(100% - 32px));
  max-width: none;
  max-height: 92dvh;
  border: 1px solid var(--md-border, #e7d9f0);
  border-radius: 26px;
  padding: 0;
  background: #fffafd;
  color: var(--md-dark, #352445);
  overflow: auto;
  box-shadow: 0 16px 90px #301d4c55;
}
.migraine-editor-dialog::backdrop { background: #34204177; }
.editor-header {
  display: grid;
  grid-template-columns: 46px minmax(0, 1fr) 46px;
  align-items: center;
  gap: 8px;
  padding: 16px 20px;
  border-bottom: 1px solid var(--md-border, #e7d9f0);
  position: sticky;
  top: 0;
  background: #fffafd;
  z-index: 3;
}
.editor-header h2 { font-size: clamp(18px, 2.2vw, 24px); margin: 0; text-align: center; }
.step-label { text-align: right; color: var(--md-muted, #796a88); font-size: 14px; }
.editor-body { padding: 24px 32px 30px; }
.muted { color: var(--md-muted, #796a88); margin: 6px 0; line-height: 1.6; }
.small { font-size: 13px; }
.center { text-align: center; }
.selection-label { margin: 16px 0; font-size: 17px; }
.edit-date-row { display: flex; align-items: center; justify-content: space-between; gap: 16px; padding: 12px 16px; border: 1px solid var(--md-border, #e7d9f0); border-radius: 16px; background: #f8f0fc; }
.edit-date-row .selection-label { margin: 0; text-align: left; font-weight: 650; }
.edit-date-button { display: inline-flex; flex-shrink: 0; align-items: center; justify-content: center; gap: 7px; color: #7845ad; background: white; border: 1px solid #e1caef; border-radius: 999px; padding: 9px 14px; font: inherit; font-size: 14px; font-weight: 650; cursor: pointer; transition: background .18s, border-color .18s; }
.edit-date-button:hover:not(:disabled) { background: #eddcf8; border-color: #b58ada; }
.edit-date-button:disabled { opacity: .5; cursor: not-allowed; }
.month-heading { display: flex; align-items: center; justify-content: space-between; gap: 12px; margin: 22px 0 20px; }
.month-heading h2 { text-align: center; font-size: 20px; margin: 0; }
.icon-button { display: grid; place-items: center; width: 44px; height: 44px; border: 0; border-radius: 50%; color: var(--md-primary, #8051b7); background: transparent; cursor: pointer; transition: background .18s, transform .18s; }
.icon-button:hover:not(:disabled) { background: #f0e2fa; transform: scale(1.05); }
.icon-button:disabled { opacity: .35; cursor: not-allowed; }
.month-grid { display: grid; grid-template-columns: repeat(7, minmax(0, 1fr)); gap: 8px; justify-items: center; align-items: center; }
.weekday { color: var(--md-muted, #796a88); font-size: 13px; }
.calendar-day { width: 100%; max-width: 56px; aspect-ratio: 1; border: 2px solid transparent; border-radius: 50%; background: transparent; color: var(--md-dark, #352445); font: inherit; font-weight: 600; cursor: pointer; display: grid; place-items: center; transition: background .18s, box-shadow .18s, transform .18s; }
.calendar-day:hover:not(:disabled) { background: #f0e2fa; box-shadow: 0 0 0 2px #bc97de; transform: scale(1.05); }
.calendar-day.today-day { box-shadow: 0 0 0 1px #b48bd5; }
.calendar-day.picked, .calendar-day.picked:hover:not(:disabled) { background: #8654be; color: white; }
.calendar-day:disabled { color: #a59aac; cursor: not-allowed; }
.editor-body fieldset { border: 0; border-bottom: 1px solid var(--md-border, #e7d9f0); margin: 16px 0; padding: 20px 0 24px; min-width: 0; }
.editor-body legend { font-size: 20px; font-weight: 700; padding: 0; }
.intensity-heading { text-align: right; margin: 8px 0 12px; color: var(--md-primary, #8051b7); font-size: 22px; }
.intensity-grid { display: grid; grid-template-columns: repeat(10, minmax(0, 1fr)); gap: 6px; }
.intensity-grid button, .location-grid button { border: 1px solid var(--md-border, #e7d9f0); background: #f8f0fc; color: var(--md-dark, #352445); font: inherit; border-radius: 12px; cursor: pointer; transition: background .2s, border-color .2s, box-shadow .2s, transform .2s; }
.intensity-grid button { min-width: 0; min-height: 52px; font-size: 18px; padding: 7px 0; }
.intensity-grid button:hover:not(:disabled), .location-grid button:hover:not(:disabled) { background: #eedcf9; border-color: #ac7fd4; box-shadow: 0 3px 14px #6e479a19; transform: translateY(-1px); }
.intensity-grid button.chosen, .location-grid button.chosen { background: #e8d3f5; border: 2px solid #905bc6; color: #5e3390; font-weight: 750; }
.range-labels { display: flex; justify-content: space-between; gap: 10px; color: var(--md-muted, #796a88); font-size: 13px; margin-top: 8px; }
.location-grid { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 10px; }
.location-grid button { min-height: 137px; display: grid; justify-items: center; align-content: center; gap: 8px; padding: 12px 8px; font-size: 14px; }
.location-grid button :deep(svg) { max-width: 86px; }
.time-grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 14px; }
.time-grid label, .extra-fields > label { display: grid; gap: 9px; color: var(--md-muted, #796a88); font-size: 14px; }
.time-grid input, .extra-fields textarea { width: 100%; min-width: 0; border: 1px solid var(--md-border, #e7d9f0); border-radius: 12px; background: white; padding: 12px; color: var(--md-dark, #352445); font: inherit; }
.time-grid input:focus-visible, .extra-fields textarea:focus-visible { outline: 2px solid #ac7fd4; outline-offset: 2px; }
.primary { border: 0; border-radius: 999px; background: linear-gradient(100deg, #9c70cd, #7548ad); color: white; min-height: 50px; padding: 13px 20px; display: inline-flex; align-items: center; justify-content: center; font: inherit; font-weight: 700; cursor: pointer; transition: box-shadow .18s, filter .18s, transform .18s; }
.primary.big { width: 100%; margin-top: 14px; }
.primary:hover:not(:disabled) { filter: brightness(1.07); box-shadow: 0 8px 24px #8351b93a; transform: translateY(-1px); }
.primary:disabled { opacity: .5; cursor: not-allowed; }
.secondary { border: 1px solid var(--md-border, #e7d9f0); border-radius: 14px; color: var(--md-primary, #8051b7); background: white; font: inherit; font-weight: 650; cursor: pointer; padding: 14px; }
.secondary:hover:not(:disabled) { background: #f2e6fb; border-color: #b88bdb; }
.expand { display: block; width: 100%; }
.extra-fields { display: grid; gap: 16px; margin-top: 18px; }
.extra-fields textarea { resize: vertical; }
.error { padding: 14px; margin: 18px 0; color: #922e54; background: #fff0f4; border: 1px solid #f5c2d5; border-radius: 12px; }
.migraine-editor-dialog button:focus-visible { outline: 3px solid #8251b7; outline-offset: 3px; }
@media(max-width: 720px) {
  .migraine-editor-dialog { width: 100%; height: 100dvh; max-height: none; border: 0; border-radius: 0; margin: 0; }
  .editor-body { padding: 18px 18px 32px; }
  .editor-header { padding: 12px 14px; }
  .editor-header h2 { font-size: 18px; }
  .location-grid { gap: 7px; }
  .location-grid button { min-height: 115px; padding: 8px 4px; font-size: 12px; }
  .time-grid { grid-template-columns: 1fr; }
  .edit-date-row { align-items: stretch; flex-direction: column; gap: 10px; }
  .edit-date-button { width: 100%; }
}
@media(max-width: 480px) {
  .intensity-grid { grid-template-columns: repeat(5, minmax(0, 1fr)); gap: 8px; }
  .intensity-grid button { min-height: 44px; font-size: 16px; }
  .location-grid { grid-template-columns: repeat(2, minmax(0, 1fr)); }
  .month-grid { gap: 4px; }
  .calendar-day { font-size: 13px; }
  .editor-body legend { font-size: 18px; }
}
@media(prefers-reduced-motion: reduce) {
  .migraine-editor-dialog button { transition: none; }
  .migraine-editor-dialog button:hover:not(:disabled) { transform: none; }
}
</style>
