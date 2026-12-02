<script setup lang="ts">
import { computed, onMounted, onBeforeUnmount, ref, nextTick } from 'vue'
import { createMedication, deleteMedication, getMedications, updateMedication } from '@/api/references'
import { getMigraineAttacks } from '@/api/migraineAttacks'
import DiaryIcon from '@/components/diary/DiaryIcon.vue'
import type { Medication } from '@/types/reference'
import type { AttackMedicationResponse, MedicationEffectiveness, MigraineAttack } from '@/types/migraineAttack'

const medications = ref<Medication[]>([])
const attacks = ref<MigraineAttack[]>([])
const catalogLoading = ref(true)
const historyLoading = ref(true)
const catalogError = ref('')
const historyError = ref('')
const actionError = ref('')
const notice = ref('')
const busy = ref(false)
const search = ref('')
const expanded = ref<string | null>(null)
const editing = ref<string | null>(null)
const formOpen = ref(false)
const name = ref('')
const nameInput = ref<HTMLInputElement | null>(null)
const formError = ref('')
let catalogGeneration = 0
let historyGeneration = 0
let disposed = false

const message = (error: unknown, fallback: string) => error instanceof Error ? error.message : fallback
async function loadCatalog() {
  const request = ++catalogGeneration
  catalogLoading.value = true
  catalogError.value = ''
  try {
    const data = await getMedications()
    if (request === catalogGeneration) medications.value = data
  } catch (error) {
    if (request === catalogGeneration) catalogError.value = message(error, 'Не удалось загрузить препараты.')
  } finally {
    if (request === catalogGeneration) catalogLoading.value = false
  }
}
async function loadHistory() {
  const request = ++historyGeneration
  historyLoading.value = true
  historyError.value = ''
  try {
    const result = new Map<string, MigraineAttack>()
    let total: number | undefined
    for (let page = 1; ; page++) {
      const data = await getMigraineAttacks({ page, pageSize: 100, sortBy: 'date', sortDirection: 'desc' })
      if (request !== historyGeneration) return
      total ??= data.totalCount
      if (data.totalCount !== total) throw new Error('История изменилась во время загрузки. Повторите запрос.')
      for (const attack of data.items) result.set(attack.id, attack)
      if (page >= data.totalPages) break
    }
    if (result.size !== total) throw new Error('Не удалось получить все записи. Повторите запрос.')
    attacks.value = [...result.values()]
  } catch (error) {
    if (request === historyGeneration) {
      attacks.value = []
      historyError.value = message(error, 'Не удалось загрузить историю приёмов.')
    }
  } finally {
    if (request === historyGeneration) historyLoading.value = false
  }
}
const historyReady = computed(() => !historyLoading.value && !historyError.value)
const statuses: { value: MedicationEffectiveness; label: string; color: string }[] = [
  { value: 'Helped', label: 'Помог', color: '#418b68' },
  { value: 'PartiallyHelped', label: 'Помог частично', color: '#a67b2f' },
  { value: 'DidNotHelp', label: 'Не помог', color: '#b85b65' },
  { value: 'NotAssessed', label: 'Не оценено', color: '#8a8197' },
]
type Intake = AttackMedicationResponse & { attackId: string; attackDate: string; attackIntensity: number }
const history = computed(() => {
  const groups = new Map<string, Intake[]>()
  for (const attack of attacks.value) {
    for (const intake of attack.medications) {
      const group = groups.get(intake.medicationId) ?? []
      group.push({ ...intake, attackId: attack.id, attackDate: attack.startDate, attackIntensity: attack.intensity })
      groups.set(intake.medicationId, group)
    }
  }
  for (const group of groups.values()) {
    group.sort((a, b) => {
      const dateOrder = (b.takenDate ?? '').localeCompare(a.takenDate ?? '')
      if (dateOrder) return dateOrder
      const timeOrder = (b.takenAt ? Date.parse(b.takenAt) : 0) - (a.takenAt ? Date.parse(a.takenAt) : 0)
      return timeOrder || b.attackDate.localeCompare(a.attackDate) || a.id.localeCompare(b.id)
    })
  }
  return groups
})
const rows = computed(() => medications.value.map(med => {
  const intakes = history.value.get(med.id) ?? []
  const counts: Record<MedicationEffectiveness, number> = { Helped: 0, PartiallyHelped: 0, DidNotHelp: 0, NotAssessed: 0 }
  for (const intake of intakes) counts[intake.effectiveness]++
  return { ...med, intakes, counts, assessed: intakes.length - counts.NotAssessed }
}).sort((a, b) => a.name.localeCompare(b.name, 'ru')))
const filtered = computed(() => rows.value.filter(med => med.name.toLocaleLowerCase('ru').includes(search.value.trim().toLocaleLowerCase('ru'))))
const totalIntakes = computed(() => rows.value.reduce((sum, med) => sum + med.intakes.length, 0))
const totalUsed = computed(() => rows.value.filter(med => med.intakes.length > 0).length)
const editTitle = computed(() => editing.value ? 'Редактировать препарат' : 'Добавить препарат')

async function openForm(med?: Medication) {
  if (busy.value) return
  editing.value = med?.id ?? null
  name.value = med?.name ?? ''
  formError.value = ''
  actionError.value = ''
  notice.value = ''
  formOpen.value = true
  await nextTick()
  nameInput.value?.focus()
}
function closeForm() {
  formOpen.value = false
  editing.value = null
  name.value = ''
  formError.value = ''
}
async function save() {
  if (busy.value) return
  const normalized = name.value.trim()
  formError.value = ''
  if (!normalized || normalized.length > 200) {
    formError.value = 'Введите название длиной от 1 до 200 символов.'
    return
  }
  const id = editing.value
  if (medications.value.some(m => m.id !== id && m.name === normalized)) {
    formError.value = 'Препарат с таким названием уже существует.'
    return
  }
  if (id && (!historyReady.value || (history.value.get(id)?.length ?? 0) > 0) && !window.confirm('Название изменится и в ранее записанных приёмах. Продолжить?')) return
  busy.value = true
  notice.value = ''
  actionError.value = ''
  try {
    if (id) await updateMedication(id, { name: normalized })
    else await createMedication({ name: normalized })
    if (disposed) return
    closeForm()
    notice.value = id ? 'Название препарата обновлено.' : 'Препарат добавлен.'
    await loadCatalog()
  } catch (error) {
    if (!disposed) formError.value = message(error, 'Не удалось сохранить препарат.')
  } finally {
    if (!disposed) busy.value = false
  }
}
async function remove(med: Medication) {
  if (busy.value || !historyReady.value || (history.value.get(med.id)?.length ?? 0) > 0) return
  if (!window.confirm(`Удалить препарат «${med.name}» из справочника?`)) return
  busy.value = true
  actionError.value = ''
  notice.value = ''
  try {
    await deleteMedication(med.id)
    if (disposed) return
    if (expanded.value === med.id) expanded.value = null
    if (editing.value === med.id) closeForm()
    notice.value = 'Препарат удалён.'
    await loadCatalog()
  } catch (error) {
    if (!disposed) {
      actionError.value = message(error, 'Не удалось удалить препарат.')
      await loadHistory()
    }
  } finally {
    if (!disposed) busy.value = false
  }
}
function toggleHistory(id: string) {
  expanded.value = expanded.value === id ? null : id
}
const formatDay = (day: string) => new Date(`${day}T00:00:00`).toLocaleDateString('ru-RU')
function intakeDate(intake: Intake): string {
  if (!intake.takenDate && !intake.takenAt) return 'Дата и время приёма неизвестны'
  if (!intake.takenAt) return `${formatDay(intake.takenDate!)} · время не указано`
  const date = new Date(intake.takenAt)
  // Calendar date belongs to the recorded intake; time is shown in browser timezone.
  const localDay = `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`
  const clock = date.toLocaleTimeString('ru-RU', { hour: '2-digit', minute: '2-digit' })
  if (intake.takenDate && localDay !== intake.takenDate) return `${formatDay(intake.takenDate)} · локальное время: ${formatDay(localDay)}, ${clock}`
  return `${formatDay(intake.takenDate ?? localDay)}, ${clock}`
}
function statusLabel(status: MedicationEffectiveness) { return statuses.find(s => s.value === status)?.label ?? 'Не оценено' }
onMounted(() => { void loadCatalog(); void loadHistory() })
onBeforeUnmount(() => { disposed = true; catalogGeneration++; historyGeneration++ })
</script>

<template>
  <div class="medications-page">
    <header class="hero">
      <div>
        <p class="eyebrow">ЛИЧНЫЙ ДНЕВНИК</p>
        <h1>Мои препараты</h1>
        <p class="muted">Управляйте личным справочником и просматривайте историю зарегистрированных приёмов.</p>
        <button type="button" class="primary" :disabled="busy || formOpen || catalogLoading || !!catalogError" @click="openForm()"><DiaryIcon name="plus" :size="19" /> Добавить препарат</button>
      </div>
      <div class="hero-icon" aria-hidden="true"><DiaryIcon name="pill" :size="52" /></div>
    </header>
    <p v-if="notice" class="notice" role="status">{{ notice }}</p>
    <p v-if="actionError" class="error" role="alert">{{ actionError }}</p>
    <section v-if="formOpen" class="panel" aria-labelledby="medication-form-title">
      <h2 id="medication-form-title">{{ editTitle }}</h2>
      <form class="form" @submit.prevent="save">
        <label for="medication-name">Название препарата</label>
        <input id="medication-name" ref="nameInput" v-model="name" type="text" maxlength="200" required :disabled="busy" autocomplete="off" />
        <p v-if="editing" class="muted small">Изменение названия распространяется на все связанные записи приёма.</p>
        <p v-if="formError" class="error" role="alert">{{ formError }}</p>
        <div class="actions"><button class="primary" type="submit" :disabled="busy">{{ busy ? 'Сохранение…' : 'Сохранить' }}</button><button class="secondary" type="button" :disabled="busy" @click="closeForm">Отмена</button></div>
      </form>
    </section>
    <p v-if="catalogLoading" class="panel muted" role="status">Загружаем справочник препаратов…</p>
    <div v-else-if="catalogError" class="panel" role="alert"><p class="error">{{ catalogError }}</p><button class="secondary" type="button" :disabled="busy" @click="loadCatalog">Повторить</button></div>
    <template v-else>
      <section class="overview" aria-label="Сводка">
        <article class="panel metric"><span>Препараты в справочнике</span><strong>{{ medications.length }}</strong></article>
        <article class="panel metric"><span>Препараты с приёмами</span><strong>{{ historyReady ? totalUsed : '—' }}</strong></article>
        <article class="panel metric"><span>Всего зарегистрировано приёмов</span><strong>{{ historyReady ? totalIntakes : '—' }}</strong></article>
      </section>
      <div v-if="historyLoading" class="panel muted" role="status">Загружаем историю приёмов…</div>
      <div v-else-if="historyError" class="panel" role="alert"><p class="error">{{ historyError }}</p><p class="muted">Удаление временно недоступно, пока история не загружена.</p><button class="secondary" type="button" :disabled="busy" @click="loadHistory">Повторить</button></div>
      <section class="panel search-panel">
        <label for="medication-search">Поиск по названию</label>
        <input id="medication-search" v-model="search" type="search" placeholder="Введите название" />
        <span class="muted small">Найдено: {{ filtered.length }} из {{ medications.length }}</span>
      </section>
      <p v-if="!medications.length" class="panel muted">Справочник пока пуст. Добавьте первый препарат или создайте его при заполнении приступа.</p>
      <p v-else-if="!filtered.length" class="panel muted">По запросу ничего не найдено.</p>
      <article v-for="med in filtered" :key="med.id" class="panel medication-card">
        <div class="card-head">
          <div class="med-name"><span class="med-icon"><DiaryIcon name="pill" /></span><div><h2>{{ med.name }}</h2><p class="muted small">{{ historyReady ? `Количество приёмов: ${med.intakes.length}` : 'История пока недоступна' }}</p></div></div>
          <div class="actions"><button class="secondary" type="button" :disabled="busy || formOpen" @click="openForm(med)">Изменить</button><button class="danger" type="button" :disabled="busy || formOpen || !historyReady || med.intakes.length > 0" @click="remove(med)">Удалить</button></div>
        </div>
        <template v-if="historyReady">
          <p v-if="med.intakes.length" class="small muted">Удаление недоступно: препарат используется в истории приступов.</p>
          <template v-if="med.intakes.length">
            <h3>Эффективность по всем приёмам</h3>
            <div class="segments" aria-hidden="true"><span v-for="status in statuses" :key="status.value" :style="{ width: `${med.counts[status.value] / med.intakes.length * 100}%`, background: status.color }" /></div>
            <div class="counts"><span v-for="status in statuses" :key="status.value"><i :style="{ background: status.color }" />{{ status.label }}: {{ med.counts[status.value] }}</span></div>
            <p class="small muted">Оценено приёмов: {{ med.assessed }} из {{ med.intakes.length }}. Это личные наблюдения, а не оценка медицинской эффективности.</p>
            <button type="button" class="secondary" :aria-expanded="expanded === med.id" :aria-controls="expanded === med.id ? `history-${med.id}` : undefined" @click="toggleHistory(med.id)">{{ expanded === med.id ? 'Скрыть историю' : 'История приёмов' }}</button>
            <section v-if="expanded === med.id" :id="`history-${med.id}`" class="history-list">
              <div v-for="intake in med.intakes" :key="`${intake.attackId}-${intake.id}`" class="intake-row">
                <div><strong>{{ intakeDate(intake) }}</strong><p class="muted small">Дозировка: {{ intake.dosage || 'не указана' }} · {{ statusLabel(intake.effectiveness) }}</p></div>
                <RouterLink :to="{ name: 'migraine-attack-details', params: { id: intake.attackId } }">Приступ {{ formatDay(intake.attackDate) }} · {{ intake.attackIntensity }}/10 <DiaryIcon name="right" :size="14" /></RouterLink>
              </div>
            </section>
          </template>
          <p v-else class="muted small">Приёмов пока нет. Препарат можно выбрать при записи приступа.</p>
        </template>
      </article>
    </template>
  </div>
</template>

<style scoped>
.medications-page { display: grid; gap: 18px; max-width: 1100px; margin: auto; min-width: 0; }
.hero { display: flex; align-items: center; justify-content: space-between; gap: 24px; padding: clamp(24px, 4vw, 42px); background: linear-gradient(115deg, #f3e7fb, #fbf7fe 65%, #f9f0fe); border: 1px solid var(--md-border); border-radius: 28px; }
.hero h1 { margin: 8px 0; color: var(--md-dark); font-size: clamp(28px, 4vw, 42px); letter-spacing: -1px; }
.eyebrow { color: var(--md-primary); font-size: 11px; font-weight: 800; letter-spacing: 1.5px; margin: 0; }
.hero-icon { display: grid; place-items: center; flex-shrink: 0; width: 110px; height: 110px; background: #e9d8f6; border-radius: 50%; color: var(--md-primary); }
.hero .primary { margin-top: 16px; }
.panel { min-width: 0; padding: 22px; background: var(--md-card); border: 1px solid var(--md-border); border-radius: 22px; box-shadow: 0 5px 20px #4b2c7010; }
h2 { color: var(--md-dark); font-size: 19px; margin: 0 0 10px; overflow-wrap: anywhere; }
h3 { font-size: 14px; margin: 18px 0 8px; }
.muted { color: var(--md-muted); margin: 5px 0; }
.small { font-size: 12px; line-height: 1.5; }
.primary, .secondary, .danger { display: inline-flex; align-items: center; justify-content: center; gap: 7px; padding: 10px 15px; border-radius: 12px; font-weight: 650; font-size: 13px; }
.primary { background: linear-gradient(100deg, #9c70cd, #7548ad); color: white; border: 1px solid transparent; }
.secondary { background: var(--md-card); border: 1px solid var(--md-border); color: var(--md-primary); }
.secondary:hover:not(:disabled) { background: var(--md-soft); }
.danger { background: #fff6f7; border: 1px solid #f0d7dc; color: #983a51; }
.actions { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; }
.overview { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 12px; }
.metric { display: grid; align-content: start; gap: 7px; }
.metric span, .search-panel label, .form label { color: var(--md-muted); font-size: 13px; }
.metric strong { font-size: 30px; color: var(--md-dark); }
.search-panel, .form { display: grid; gap: 9px; }
input { width: 100%; box-sizing: border-box; min-height: 42px; padding: 10px 12px; border-radius: 12px; border: 1px solid var(--md-border); background: var(--md-card); color: var(--md-dark); }
.card-head, .med-name { display: flex; align-items: center; gap: 12px; min-width: 0; }
.card-head { justify-content: space-between; flex-wrap: wrap; }
.med-name { flex: 1 1 200px; }
.med-name h2 { margin: 0; }
.med-icon { display: grid; place-items: center; color: var(--md-primary); background: var(--md-soft); width: 48px; height: 48px; border-radius: 14px; flex-shrink: 0; }
.segments { display: flex; height: 10px; background: var(--md-soft); border-radius: 999px; overflow: hidden; }
.counts { display: flex; flex-wrap: wrap; gap: 7px 16px; color: var(--md-muted); font-size: 12px; margin-top: 8px; }
.counts span { display: inline-flex; align-items: center; gap: 5px; }
.counts i { width: 8px; height: 8px; border-radius: 50%; flex-shrink: 0; }
.medication-card > .secondary { margin-top: 8px; }
.history-list { display: grid; margin-top: 12px; }
.intake-row { display: flex; align-items: center; justify-content: space-between; gap: 10px; flex-wrap: wrap; padding: 12px 0; border-top: 1px solid var(--md-border); font-size: 13px; }
.intake-row a { display: inline-flex; align-items: center; gap: 4px; color: var(--md-primary); text-decoration: none; }
.intake-row a:hover { text-decoration: underline; }
.notice, .error { padding: 12px 15px; border-radius: 12px; margin: 0; overflow-wrap: anywhere; }
.notice { background: var(--md-soft); color: var(--md-primary); }
.error { background: #fce9ed; color: #892d45; }
@media (max-width: 600px) { .hero { padding: 22px; } .hero-icon { display: none; } .panel { padding: 16px; } .overview { grid-template-columns: 1fr; } }
</style>
