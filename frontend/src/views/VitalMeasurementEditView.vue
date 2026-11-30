<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'

import { getVitalMeasurementById, updateVitalMeasurement } from '@/api/vitalMeasurements'
import { getMigraineAttackById } from '@/api/migraineAttacks'
import { isMeasurementWithinAttack, measuredAtWithLocalOffset } from '@/utils/vitalAttackPeriod'
import VitalMeasurementContextFields from '@/components/vitals/VitalMeasurementContextFields.vue'

import type { BodyPosition, SaveVitalMeasurementRequest } from '@/types/vitalMeasurement'

const props = withDefaults(defineProps<{
  embedded?: boolean
  embeddedMeasurementId?: string | null
}>(), { embedded: false, embeddedMeasurementId: null })
const emit = defineEmits<{
  (event: 'saved'): void
  (event: 'cancel'): void
}>()

const route = useRoute()
const router = useRouter()
const measurementId = props.embeddedMeasurementId ?? String(route.params.id)

const loading = ref(true)
const saving = ref(false)
const loadError = ref('')
const errorMessage = ref('')

const systolicPressure = ref<number | ''>('')
const diastolicPressure = ref<number | ''>('')
const pulse = ref<number | ''>('')
const measuredAt = ref('')
const notes = ref('')
const bodyPosition = ref<BodyPosition | null>(null)
const migraineAttackId = ref<string | null>(null)

// Преобразование ISO-даты из API в локальное время для datetime-local.
function toLocalDateTime(value: string): string {
  const date = new Date(value)
  if (Number.isNaN(date.getTime())) {
    throw new Error('Сервер вернул некорректную дату измерения.')
  }

  const pad = (part: number) => String(part).padStart(2, '0')

  return (
    `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}` +
    `T${pad(date.getHours())}:${pad(date.getMinutes())}`
  )
}

async function loadMeasurement() {
  loading.value = true
  loadError.value = ''

  try {
    const measurement = await getVitalMeasurementById(measurementId)

    systolicPressure.value = measurement.systolicPressure
    diastolicPressure.value = measurement.diastolicPressure
    pulse.value = measurement.pulse
    measuredAt.value = toLocalDateTime(measurement.measuredAt)
    notes.value = measurement.notes ?? ''
    bodyPosition.value = measurement.bodyPosition
    migraineAttackId.value = measurement.migraineAttackId
  } catch (error) {
    loadError.value = error instanceof Error ? error.message : 'Не удалось загрузить измерение.'
  } finally {
    loading.value = false
  }
}

function validateForm(): boolean {
  errorMessage.value = ''

  if (
    systolicPressure.value === '' ||
    diastolicPressure.value === '' ||
    pulse.value === '' ||
    !measuredAt.value
  ) {
    errorMessage.value = 'Заполните все обязательные поля.'
    return false
  }

  const systolic = Number(systolicPressure.value)
  const diastolic = Number(diastolicPressure.value)
  const heartRate = Number(pulse.value)

  if (!Number.isInteger(systolic) || systolic < 1 || systolic > 300) {
    errorMessage.value = 'Систолическое давление должно быть целым числом от 1 до 300.'
    return false
  }

  if (!Number.isInteger(diastolic) || diastolic < 1 || diastolic > 200) {
    errorMessage.value = 'Диастолическое давление должно быть целым числом от 1 до 200.'
    return false
  }

  if (systolic <= diastolic) {
    errorMessage.value = 'Систолическое давление должно быть выше диастолического.'
    return false
  }

  if (!Number.isInteger(heartRate) || heartRate < 1 || heartRate > 300) {
    errorMessage.value = 'Пульс должен быть целым числом от 1 до 300.'
    return false
  }

  if (Number.isNaN(new Date(measuredAt.value).getTime())) {
    errorMessage.value = 'Укажите корректную дату и время измерения.'
    return false
  }

  if (notes.value.length > 1000) {
    errorMessage.value = 'Заметки не должны превышать 1000 символов.'
    return false
  }

  return true
}

async function submitForm() {
  if (loading.value || saving.value || !validateForm()) return

  const data: SaveVitalMeasurementRequest = {
    systolicPressure: Number(systolicPressure.value),
    diastolicPressure: Number(diastolicPressure.value),
    pulse: Number(pulse.value),
    measuredAt: measuredAtWithLocalOffset(measuredAt.value),
    notes: notes.value.trim() || null,
    // Explicit null clears an existing value; omission would preserve it on PUT.
    bodyPosition: bodyPosition.value,
    migraineAttackId: migraineAttackId.value,
  }

  saving.value = true
  errorMessage.value = ''

  try {
    if (migraineAttackId.value) {
      const selectedAttack = await getMigraineAttackById(migraineAttackId.value)
      if (!isMeasurementWithinAttack(measuredAt.value, selectedAttack)) {
        errorMessage.value = 'Измерение не совпадает с датой или временем выбранного приступа мигрени. Укажите подходящий приступ или снимите привязку.'
        return
      }
    }

    await updateVitalMeasurement(measurementId, data)
    if (props.embedded) {
      emit('saved')
    } else {
      await router.push({ name: 'vital-measurements' })
    }
  } catch (error) {
    errorMessage.value = error instanceof Error ? error.message : 'Не удалось сохранить изменения.'
  } finally {
    saving.value = false
  }
}

onMounted(() => {
  void loadMeasurement()
})
defineExpose({ isSaving: () => saving.value })
</script>

<template>
  <div class="edit-page">
    <header v-if="!props.embedded" class="page-header">
      <RouterLink to="/vital-measurements" class="back-link"> ← К истории измерений </RouterLink>

      <span class="eyebrow">ДНЕВНИК ЗДОРОВЬЯ</span>
      <h1>Редактирование измерения</h1>
    </header>

    <section v-if="loading" class="state-panel" role="status">Загрузка измерения...</section>

    <section v-else-if="loadError" class="state-panel" role="alert">
      <p>{{ loadError }}</p>
      <button type="button" class="secondary-button" @click="loadMeasurement">
        Повторить попытку
      </button>
    </section>

    <form v-else class="measurement-form" @submit.prevent="submitForm">
      <section class="form-section">
        <h2>Артериальное давление</h2>

        <div class="form-grid">
          <div class="form-field">
            <label for="systolic">Систолическое (верхнее) *</label>
            <div class="input-wrapper">
              <input
                id="systolic"
                v-model.number="systolicPressure"
                type="number"
                min="1"
                max="300"
                step="1"
                :disabled="saving"
                required
              />
              <span class="unit">мм рт. ст.</span>
            </div>
          </div>

          <div class="form-field">
            <label for="diastolic">Диастолическое (нижнее) *</label>
            <div class="input-wrapper">
              <input
                id="diastolic"
                v-model.number="diastolicPressure"
                type="number"
                min="1"
                max="200"
                step="1"
                :disabled="saving"
                required
              />
              <span class="unit">мм рт. ст.</span>
            </div>
          </div>
        </div>
      </section>

      <section class="form-section">
        <h2>Частота сердечных сокращений</h2>

        <div class="form-field">
          <label for="pulse">Пульс *</label>
          <div class="input-wrapper">
            <input
              id="pulse"
              v-model.number="pulse"
              type="number"
              min="1"
              max="300"
              step="1"
              :disabled="saving"
              required
            />
            <span class="unit">уд/мин</span>
          </div>
        </div>
      </section>

      <section class="form-section">
        <h2>Дата и время измерения</h2>
        <div class="form-field">
          <label for="measuredAt">Дата и время *</label>
          <input
            id="measuredAt"
            v-model="measuredAt"
            type="datetime-local"
            :disabled="saving"
            required
          />
        </div>
      </section>

      <section class="form-section">
        <h2>Обстоятельства измерения</h2>
        <VitalMeasurementContextFields
          v-model:body-position="bodyPosition"
          v-model:migraine-attack-id="migraineAttackId"
          :measured-at="measuredAt"
          :disabled="saving"
        />
      </section>

      <section class="form-section">
        <h2>Дополнительные заметки</h2>
        <div class="form-field">
          <label for="notes">Комментарий</label>
          <textarea
            id="notes"
            v-model="notes"
            rows="3"
            maxlength="1000"
            :disabled="saving"
            placeholder="Дополнительная информация об измерении"
          ></textarea>
          <span class="character-count">{{ notes.length }} / 1000</span>
        </div>
      </section>

      <div v-if="errorMessage" class="error-message" role="alert">
        {{ errorMessage }}
      </div>

      <div class="form-actions">
        <button v-if="props.embedded" type="button" class="cancel-button" :disabled="saving" @click="emit('cancel')">Отмена</button>
        <RouterLink v-else to="/vital-measurements" class="cancel-button">Отмена</RouterLink>
        <button type="submit" class="save-button" :disabled="saving">
          {{ saving ? 'Сохранение...' : 'Сохранить изменения' }}
        </button>
      </div>
    </form>
  </div>
</template>

<style scoped>
/* Vital editor style aligned with MigraineAttackDialog.vue.
   Added as a second scoped style block to preserve all existing form logic. */
.create-page,
.edit-page {
  box-sizing: border-box;
  width: 100%;
  max-width: 820px;
  max-width: 820px;
  margin: 0 auto 32px;
  overflow: hidden;
  border: 1px solid var(--md-border, #e7d9f0);
  border-radius: 26px;
  background: #fffafd;
  color: var(--md-dark, #352445);
  box-shadow: 0 14px 45px #41215c12;
}

.page-header {
  margin: 0;
  padding: 22px 30px 24px;
  border-bottom: 1px solid var(--md-border, #e7d9f0);
  background: linear-gradient(120deg, #f6ebfc 0%, #fffafd 82%);
}

.back-link {
  display: inline-flex;
  align-items: center;
  min-height: 34px;
  gap: 6px;
  margin: 0 0 12px;
  padding: 5px 12px;
  border: 1px solid #e3cdef;
  border-radius: 999px;
  background: #ffffffc9;
  color: var(--md-primary, #7950b5);
  font-size: 13px;
  font-weight: 650;
  text-decoration: none;
  transition: background-color 180ms ease, border-color 180ms ease;
}

.back-link:hover {
  border-color: #bc99d9;
  background: #eee0fa;
  text-decoration: none;
}

.eyebrow {
  display: block;
  margin: 0 0 7px;
  color: var(--md-primary, #7950b5);
  font-size: 11px;
  font-weight: 750;
  letter-spacing: 1.6px;
}

.page-header h1,
h1 {
  margin: 0;
  color: var(--md-dark, #352445);
  font-size: clamp(22px, 2.6vw, 27px);
  font-weight: 750;
  line-height: 1.25;
  letter-spacing: -0.6px;
}

.page-header p {
  margin: 7px 0 0;
  color: var(--md-muted, #796a88);
  font-size: 13px;
  display: none; /* Объяснение дублирует заголовок формы. */
}

.measurement-form {
  display: block;
  padding: 4px 30px 28px;
}

.form-section {
  margin: 0;
  padding: 22px 0 23px;
  border: 0;
  border-bottom: 1px solid var(--md-border, #e7d9f0);
  border-radius: 0;
  background: transparent;
  box-shadow: none;
}

.form-section h2 {
  margin: 0 0 15px;
  color: var(--md-dark, #352445);
  font-size: 18px;
  font-weight: 750;
  line-height: 1.35;
}

.section-description {
  display: none; /* Предыдущие длинные пояснения не нужны. */
  margin: -4px 0 14px;
  color: var(--md-muted, #796a88);
  font-size: 13px;
  line-height: 1.45;
}

.form-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 13px;
}

.form-field {
  display: flex;
  flex-direction: column;
  gap: 8px;
  min-width: 0;
}

.form-field label {
  color: #554363;
  font-size: 13px;
  font-weight: 650;
}

.input-wrapper {
  display: flex;
  align-items: center;
  min-width: 0;
  overflow: hidden;
  min-height: 49px;
  border: 1px solid #e0cfea;
  border-radius: 12px;
  background: white;
  transition: border-color 180ms ease, box-shadow 180ms ease;
}

.input-wrapper:hover {
  border-color: #c4a5dd;
}

.input-wrapper:focus-within {
  border-color: #aa7ace;
  outline: none;
  box-shadow: 0 0 0 3px #cfa9e33f;
}

.input-wrapper input {
  flex: 1;
  width: 100%;
  min-width: 0;
  border: none;
  outline: none;
  background: transparent;
  font: inherit;
  min-height: 47px;
  padding: 10px 13px;
  color: var(--md-dark, #352445);
  font-size: 15px;
}

.unit {
  white-space: nowrap;
  padding: 0 12px 0 4px;
  color: #9988a5;
  font-size: 11px;
}

input[type='datetime-local'],
textarea {
  box-sizing: border-box;
  display: block;
  width: 100%;
  min-width: 0;
  min-height: 49px;
  padding: 11px 13px;
  border: 1px solid #e0cfea;
  border-radius: 12px;
  background: white;
  color: var(--md-dark, #352445);
  font: inherit;
  font-size: 15px;
  transition: border-color 180ms ease, box-shadow 180ms ease;
}

input[type='datetime-local']:focus,
textarea:focus {
  border-color: #aa7ace;
  outline: none;
  box-shadow: 0 0 0 3px #cfa9e33f;
}

textarea {
  resize: vertical;
  min-height: 96px;
  max-height: 260px;
  line-height: 1.5;
}

.character-count {
  align-self: flex-end;
  color: #9b8ba6;
  font-size: 11px;
}

.measurement-form :deep(.context-fields) {
  gap: 14px;
}

.measurement-form :deep(.context-field) {
  gap: 8px;
}

.measurement-form :deep(.context-field > p:not(.context-error)) {
  display: none; /* Скрываем только пояснения, не ошибки связи с приступом. */
}

.measurement-form :deep(.context-field label) {
  color: #554363;
  font-size: 13px;
  font-weight: 650;
}

.measurement-form :deep(.context-field select) {
  min-height: 49px;
  border-color: #e0cfea;
  border-radius: 12px;
  background: white;
  font-size: 14px;
}

.measurement-form :deep(.context-field select:focus-visible) {
  outline: 3px solid #dfc4f4;
  outline-offset: 1px;
}

.error-message {
  margin-top: 18px;
  padding: 12px 14px;
  border: 1px solid #f1c5d5;
  border-radius: 12px;
  background: #fff0f4;
  color: #a73659;
  font-size: 13px;
  line-height: 1.5;
}

.form-actions {
  display: flex;
  flex-direction: row;
  align-items: stretch;
  justify-content: flex-end;
  gap: 12px;
  margin: 22px 0 0;
}

.cancel-button,
.save-button {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-height: 50px;
  padding: 12px 20px;
  border-radius: 999px;
  font: inherit;
  font-size: 14px;
  font-weight: 700;
  text-align: center;
  text-decoration: none;
  cursor: pointer;
  transition: background-color 180ms ease, box-shadow 180ms ease, transform 180ms ease;
}

.cancel-button {
  flex: 0 0 auto;
  border: 1px solid #dfc5ee;
  background: #fff;
  color: var(--md-primary, #7950b5);
}

.cancel-button:hover {
  border-color: #bf9bdf;
  background: #f4eafa;
}

.save-button {
  flex: 1 1 auto;
  border: 0;
  background: linear-gradient(100deg, #9c70cd, #7548ad);
  color: #fff;
  box-shadow: 0 8px 18px #8050ac20;
}

.save-button:hover:not(:disabled) {
  background: linear-gradient(100deg, #a77ed2, #8051b8);
  box-shadow: 0 10px 22px #8050ac33;
  transform: translateY(-1px);
}

.save-button:disabled {
  opacity: 0.55;
  box-shadow: none;
}

.state-panel {
  margin: 24px 30px;
  border: 1px solid var(--md-border, #e7d9f0);
  border-radius: 16px;
  background: #fff;
  color: var(--md-muted, #796a88);
  text-align: center;
}

.secondary-button {
  padding: 11px 16px;
  border: 1px solid #dfc5ee;
  border-radius: 999px;
  background: #fff;
  font: inherit;
  cursor: pointer;
  color: var(--md-primary, #7950b5);
}

@media (max-width: 640px) {
  .create-page,
  .edit-page {
    margin-bottom: 0;
    border-radius: 20px;
  }

  .page-header {
    padding: 18px 20px;
  }

  .measurement-form {
    padding: 4px 20px 24px;
  }

  .form-section {
    padding: 19px 0 20px;
  }

  .form-section h2 {
    font-size: 17px;
  }

  .form-grid {
    grid-template-columns: 1fr;
  }

  .form-actions {
    flex-direction: column-reverse;
  }

  .cancel-button,
  .save-button {
    width: 100%;
  }
}

@media (prefers-reduced-motion: reduce) {
  .back-link,
  .input-wrapper,
  input[type='datetime-local'],
  textarea,
  .cancel-button,
  .save-button {
    transition: none;
  }

  .save-button:hover:not(:disabled) {
    transform: none;
  }
}
</style>
