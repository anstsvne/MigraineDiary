<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import DiaryIcon from '@/components/diary/DiaryIcon.vue'
import { downloadDiaryArchive } from '@/api/dataExport'
import type { ExportRange } from '@/api/dataExport'
import { addDays, addMonths, dateKey, validDay } from '@/utils/combinedAnalytics'

type Preset = 'week' | 'month' | 'threeMonths' | 'sixMonths' | 'year' | 'custom' | 'allTime'
const options: { value: Preset; label: string }[] = [
  { value: 'week', label: 'Неделя' },
  { value: 'month', label: 'Месяц' },
  { value: 'threeMonths', label: '3 месяца' },
  { value: 'sixMonths', label: 'Полгода' },
  { value: 'year', label: 'Год' },
  { value: 'custom', label: 'Свой период' },
  { value: 'allTime', label: 'Всё время' },
]
const today = dateKey(new Date())
const selected = ref<Preset>('allTime')
const customFrom = ref(addMonths(today, -1))
const customTo = ref(today)
const range = computed<ExportRange | null>(() => {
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
  return validDay(from) && validDay(to) && from <= to && to <= today && from >= '0001-01-01' ? { from, to } : null
})
const invalid = computed(() => selected.value !== 'allTime' && range.value === null)
const formatDay = (day: string) => new Date(`${day}T00:00:00`).toLocaleDateString('ru-RU')
const rangeLabel = computed(() => invalid.value ? 'Укажите корректные даты' : range.value ? `${formatDay(range.value.from)} — ${formatDay(range.value.to)}` : 'Вся история записей')
const busy = ref(false)
const error = ref('')
const notice = ref('')
let controller: AbortController | null = null
let disposed = false
watch([selected, customFrom, customTo], () => { error.value = ''; notice.value = '' })

async function exportData() {
  if (busy.value || invalid.value) return
  const requestedRange = range.value
  const request = new AbortController()
  controller = request
  busy.value = true
  error.value = ''
  notice.value = ''
  try {
    const blob = await downloadDiaryArchive(requestedRange, request.signal)
    if (disposed || request.signal.aborted) return
    const name = requestedRange ? `migraine-diary-${requestedRange.from}_${requestedRange.to}.zip` : `migraine-diary-all-${dateKey(new Date())}.zip`
    const url = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = url
    link.download = name
    try {
      document.body.appendChild(link)
      link.click()
      notice.value = 'Архив сформирован и передан браузеру для скачивания.'
    } finally {
      link.remove()
      window.setTimeout(() => URL.revokeObjectURL(url), 30000)
    }
  } catch (e) {
    if (!disposed && !request.signal.aborted) error.value = e instanceof Error ? e.message : 'Не удалось экспортировать данные.'
  } finally {
    if (controller === request) controller = null
    if (!disposed) busy.value = false
  }
}
onBeforeUnmount(() => { disposed = true; controller?.abort() })
</script>

<template>
  <div class="export-page">
    <header class="hero">
      <div>
        <p class="eyebrow">ЛИЧНЫЙ ДНЕВНИК</p>
        <h1>Экспорт данных</h1>
        <p class="muted">Скачайте записи дневника за выбранный период, чтобы сохранить их или показать специалисту.</p>
      </div>
      <div class="hero-icon" aria-hidden="true"><DiaryIcon name="download" :size="52" /></div>
    </header>
    <section class="panel" aria-labelledby="export-period-title">
      <h2 id="export-period-title">Период выгрузки</h2>
      <p class="muted">{{ rangeLabel }}</p>
      <div class="period-options">
        <button v-for="option in options" :key="option.value" type="button" :class="{ active: selected === option.value }" :aria-pressed="selected === option.value" :disabled="busy" @click="selected = option.value">{{ option.label }}</button>
      </div>
      <div v-if="selected === 'custom'" class="custom-period">
        <label>Начало периода<input v-model="customFrom" type="date" :max="today" :disabled="busy" /></label>
        <label>Конец периода<input v-model="customTo" type="date" :min="customFrom" :max="today" :disabled="busy" /></label>
      </div>
      <p v-if="invalid" class="error" role="alert">Укажите обе даты. Начало не может быть позже окончания, а окончание — позже сегодняшнего дня.</p>
      <p class="note">Границы периода включительны. Приступы, пересекающие границы периода, выгружаются целиком, вместе с их симптомами, триггерами и приёмами препаратов. Измерения отбираются по локальному времени браузера.</p>
    </section>
    <section class="panel" aria-labelledby="export-content-title">
      <h2 id="export-content-title">Что входит в архив</h2>
      <div class="file-grid">
        <article class="file-card">
          <span class="file-icon"><DiaryIcon name="brain" :size="26" /></span>
          <h3>Приступы мигрени</h3>
          <code>migraine-attacks.csv</code>
          <p>Даты, время, продолжительность, интенсивность, локализация, симптомы, триггеры, заметки и приёмы препаратов с оценкой эффективности.</p>
        </article>
        <article class="file-card">
          <span class="file-icon"><DiaryIcon name="pulse" :size="26" /></span>
          <h3>Давление и пульс</h3>
          <code>vital-measurements.csv</code>
          <p>Систолическое и диастолическое давление, пульс, время измерения, положение тела, заметки и связь с приступом.</p>
        </article>
      </div>
      <p class="note">Формат CSV: UTF-8 с BOM, разделитель — точка с запятой. Временные отметки в файлах выгружаются в UTC; календарные даты сохраняются отдельно. При отсутствии записей файлы содержат только заголовки.</p>
    </section>
    <section class="panel download-panel" aria-labelledby="download-title">
      <div><h2 id="download-title">Скачать архив</h2><p class="muted">ZIP · два CSV-файла</p></div>
      <button class="primary" type="button" :disabled="busy || invalid" @click="exportData"><DiaryIcon name="download" :size="20" />{{ busy ? 'Формируем архив…' : 'Скачать ZIP' }}</button>
      <p v-if="busy" class="note full" role="status" aria-live="polite">Получаем данные с сервера. При большой истории это может занять некоторое время.</p>
      <p v-if="notice" class="notice full" role="status">{{ notice }}</p>
      <p v-if="error" class="error full" role="alert">{{ error }} Можно повторить скачивание.</p>
      <p class="note full">Архив содержит личные сведения о здоровье. Храните его в безопасном месте и передавайте только тем, кому доверяете. Экспорт не является медицинским заключением или полной резервной копией аккаунта.</p>
    </section>
  </div>
</template>

<style scoped>
.export-page { display: grid; gap: 18px; max-width: 1100px; margin: auto; min-width: 0; }
.hero { display: flex; align-items: center; justify-content: space-between; gap: 24px; padding: clamp(24px, 4vw, 42px); background: linear-gradient(115deg, #f3e7fb, #fbf7fe 65%, #f9f0fe); border: 1px solid var(--md-border); border-radius: 28px; }
.hero h1 { margin: 8px 0; font-size: clamp(28px, 4vw, 42px); letter-spacing: -1px; color: var(--md-dark); }
.eyebrow { color: var(--md-primary); font-size: 11px; font-weight: 800; letter-spacing: 1.5px; margin: 0; }
.hero-icon { display: grid; place-items: center; flex-shrink: 0; width: 110px; height: 110px; background: #e9d8f6; color: var(--md-primary); border-radius: 50%; }
.panel { min-width: 0; padding: 24px; border: 1px solid var(--md-border); border-radius: 24px; background: var(--md-card); box-shadow: 0 5px 20px #4b2c7010; }
h2 { margin: 0 0 12px; color: var(--md-dark); font-size: 19px; }
h3 { margin: 0; font-size: 16px; }
.muted { color: var(--md-muted); margin: 5px 0; }
.note { color: var(--md-muted); font-size: 12px; line-height: 1.6; margin: 16px 0 0; }
.period-options { display: flex; flex-wrap: wrap; gap: 9px; margin-top: 16px; }
.period-options button { padding: 10px 17px; border: 1px solid var(--md-border); border-radius: 12px; background: var(--md-card); color: var(--md-dark); font: inherit; font-size: 13px; font-weight: 600; }
.period-options button:hover:not(:disabled) { border-color: #b58dd8; background: #f4e9fb; }
.period-options button.active { background: var(--md-primary); border-color: var(--md-primary); color: white; }
.custom-period { display: flex; flex-wrap: wrap; gap: 16px; margin-top: 20px; }
.custom-period label { display: grid; gap: 7px; font-size: 12px; color: var(--md-muted); }
.custom-period input { min-height: 42px; padding: 8px 11px; border: 1px solid var(--md-border); border-radius: 10px; color: var(--md-dark); background: var(--md-card); }
.file-grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 14px; }
.file-card { display: grid; align-content: start; gap: 8px; padding: 18px; border: 1px solid var(--md-border); border-radius: 18px; min-width: 0; }
.file-icon { display: grid; place-items: center; width: 48px; height: 48px; border-radius: 14px; background: var(--md-soft); color: var(--md-primary); }
.file-card code { color: var(--md-primary); font-size: 12px; overflow-wrap: anywhere; }
.file-card p { margin: 0; color: var(--md-muted); font-size: 13px; line-height: 1.6; }
.download-panel { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 12px; }
.primary { display: inline-flex; align-items: center; justify-content: center; gap: 9px; background: linear-gradient(100deg, #9c70cd, #7548ad); color: white; border: 0; border-radius: 12px; padding: 13px 22px; font-weight: 700; }
.full { flex: 1 0 100%; box-sizing: border-box; }
.notice, .error { padding: 12px 15px; border-radius: 12px; margin: 8px 0 0; overflow-wrap: anywhere; }
.notice { background: var(--md-soft); color: var(--md-primary); }
.error { background: #fce9ed; color: #892d45; }
@media (max-width: 600px) { .hero { padding: 22px; } .hero-icon { display: none; } .panel { padding: 16px; } .file-grid { grid-template-columns: 1fr; } .download-panel .primary { width: 100%; } }
</style>
