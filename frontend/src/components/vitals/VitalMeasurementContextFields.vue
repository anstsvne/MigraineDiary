<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { getMigraineAttackById, getMigraineAttacks } from '@/api/migraineAttacks'
import type { MigraineAttack } from '@/types/migraineAttack'
import type { BodyPosition } from '@/types/vitalMeasurement'
import { isMeasurementWithinAttack } from '@/utils/vitalAttackPeriod'

const props = withDefaults(defineProps<{
  bodyPosition: BodyPosition | null
  migraineAttackId: string | null
  measuredAt: string
  disabled?: boolean
}>(), { disabled: false })

const emit = defineEmits<{
  'update:bodyPosition': [value: BodyPosition | null]
  'update:migraineAttackId': [value: string | null]
}>()

const attacks = ref<MigraineAttack[]>([])
const selectedAttack = ref<MigraineAttack | null>(null)
const nextPage = ref(1)
const totalPages = ref(1)
const loading = ref(false)
const loadingSelected = ref(false)
const loadError = ref('')

const options = computed(() => {
  const byId = new Map(attacks.value.map((attack) => [attack.id, attack]))
  if (selectedAttack.value) byId.set(selectedAttack.value.id, selectedAttack.value)
  return Array.from(byId.values()).filter((attack) =>
    isMeasurementWithinAttack(props.measuredAt, attack),
  )
})
const canLoadMore = computed(() => nextPage.value <= totalPages.value)
const selectedDateMismatch = computed(() => {
  const attack = selectedAttack.value?.id === props.migraineAttackId
    ? selectedAttack.value
    : attacks.value.find((candidate) => candidate.id === props.migraineAttackId)
  return attack != null && !isMeasurementWithinAttack(props.measuredAt, attack)
})

function formatAttack(attack: MigraineAttack): string {
  const range = attack.startDate === attack.endDate
    ? attack.startDate
    : `${attack.startDate} — ${attack.endDate}`
  return `${range} · Интенсивность ${attack.intensity}/10`
}

function updateBodyPosition(event: Event): void {
  const value = (event.target as HTMLSelectElement).value
  emit('update:bodyPosition', value ? value as BodyPosition : null)
}

function updateAttack(event: Event): void {
  const value = (event.target as HTMLSelectElement).value
  emit('update:migraineAttackId', value || null)
}

async function loadMore(): Promise<void> {
  if (loading.value || !canLoadMore.value) return
  loading.value = true
  loadError.value = ''
  try {
    const result = await getMigraineAttacks({
      page: nextPage.value,
      pageSize: 50,
      sortBy: 'date',
      sortDirection: 'desc',
    })
    const byId = new Map(attacks.value.map((attack) => [attack.id, attack]))
    for (const attack of result.items) byId.set(attack.id, attack)
    attacks.value = Array.from(byId.values())
    totalPages.value = result.totalPages
    nextPage.value += 1
  } catch (error) {
    loadError.value = error instanceof Error ? error.message : 'Не удалось загрузить приступы.'
  } finally {
    loading.value = false
  }
}

watch(() => props.migraineAttackId, async (id, _, onCleanup) => {
  selectedAttack.value = null
  loadingSelected.value = false
  if (!id || attacks.value.some((attack) => attack.id === id)) return
  let cancelled = false
  onCleanup(() => { cancelled = true })
  loadingSelected.value = true
  try {
    const attack = await getMigraineAttackById(id)
    if (!cancelled && props.migraineAttackId === id) selectedAttack.value = attack
  } catch {
    // Сохраняем идентификатор в форме; возможную ошибку проверит API при сохранении.
  } finally {
    if (!cancelled) loadingSelected.value = false
  }
}, { immediate: true })

onMounted(() => { void loadMore() })
</script>

<template>
  <div class="context-fields">
    <div class="context-field">
      <label for="vital-body-position">Положение тела</label>
      <select
        id="vital-body-position"
        :value="bodyPosition ?? ''"
        :disabled="disabled"
        @change="updateBodyPosition"
      >
        <option value="">Не указано</option>
        <option value="Sitting">Сидя</option>
        <option value="Standing">Стоя</option>
        <option value="Lying">Лёжа</option>
      </select>
    </div>

    <div class="context-field">
      <label for="vital-attack-link">Связанный приступ мигрени</label>
      <select
        id="vital-attack-link"
        :value="migraineAttackId ?? ''"
        :disabled="disabled"
        @change="updateAttack"
      >
        <option value="">Без привязки к приступу</option>
        <option
          v-if="migraineAttackId && !options.some((a) => a.id === migraineAttackId)"
          :value="migraineAttackId"
        >
          {{ loadingSelected ? 'Загрузка связанного приступа…' : 'Связанный приступ (недоступен в списке)' }}
        </option>
        <option v-for="attack in options" :key="attack.id" :value="attack.id">
          {{ formatAttack(attack) }}
        </option>
      </select>
      <p v-if="selectedDateMismatch" class="context-error" role="alert">
        Выбранный приступ не совпадает с датой или временем измерения. Измените измерение либо снимите привязку.
      </p>
      <div class="context-load-actions">
        <button
          v-if="canLoadMore"
          type="button"
          :disabled="disabled || loading"
          @click="loadMore"
        >
          {{ loading ? 'Загрузка…' : 'Показать ещё приступы' }}
        </button>
        <span v-if="loading && attacks.length === 0" role="status">Загружаем приступы…</span>
      </div>
      <p v-if="loadError" class="context-error" role="alert">
        {{ loadError }}
        <button type="button" :disabled="disabled" @click="loadMore">Повторить</button>
      </p>
    </div>
  </div>
</template>

<style scoped>
.context-fields { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 18px; }
.context-field { display: flex; flex-direction: column; gap: 10px; min-width: 0; }
.context-field label { color: #352445; font-size: 14px; font-weight: 700; }
.context-field select { width: 100%; min-width: 0; padding: 12px 14px; border: 1px solid #e0d5ec; border-radius: 12px; background: #fff; color: #352445; font: inherit; }
.context-field select:focus-visible { outline: 3px solid #dfc4f4; outline-offset: 2px; }
.context-field select:disabled { opacity: .65; cursor: not-allowed; }
.context-field p { margin: 0; color: #796a88; font-size: 13px; line-height: 1.5; }
.context-load-actions { display: flex; align-items: center; flex-wrap: wrap; gap: 12px; }
.context-load-actions button, .context-error button { border: 1px solid #e5d6f2; border-radius: 10px; padding: 8px 12px; background: #f6effb; color: #7043a7; font: inherit; font-size: 13px; font-weight: 700; cursor: pointer; }
.context-load-actions button:hover:not(:disabled), .context-error button:hover:not(:disabled) { background: #ece0f8; }
.context-load-actions button:disabled { opacity: .55; cursor: wait; }
.context-load-actions span { color: #796a88; font-size: 13px; }
.context-field .context-error { color: #b23a4a; }
@media (max-width: 640px) { .context-fields { grid-template-columns: 1fr; } }
</style>
