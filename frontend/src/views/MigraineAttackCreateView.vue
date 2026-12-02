<script setup lang="ts">
import { ref } from 'vue'
import { useRouter } from 'vue-router'

import { createMigraineAttack } from '@/api/migraineAttacks'
import AttackRelatedFields from '@/components/attacks/AttackRelatedFields.vue'

import type {
  PainLocation,
  SaveMigraineAttackRequest,
  AttackSymptomRequest,
  AttackTriggerRequest,
  AttackMedicationRequest,
} from '@/types/migraineAttack'

const router = useRouter()

// Календарные даты
const startDate = ref('')
const endDate = ref('')

// Необязательное точное время
const startTime = ref('')
const endTime = ref('')

// Характеристики боли
const intensity = ref(5)
const painLocation = ref<PainLocation | ''>('')
const painLocationDescription = ref('')
const notes = ref('')

// Дополнительные сведения
const symptoms = ref<AttackSymptomRequest[]>([])
const triggers = ref<AttackTriggerRequest[]>([])
const medications = ref<AttackMedicationRequest[]>([])

// Состояние формы
const saving = ref(false)
const errorMessage = ref('')

const painLocations: {
  value: PainLocation
  label: string
}[] = [
  { value: 'LeftSide', label: 'Левая сторона головы' },
  { value: 'RightSide', label: 'Правая сторона головы' },
  { value: 'BothSides', label: 'Обе стороны головы' },
  { value: 'Forehead', label: 'Лоб' },
  { value: 'Temples', label: 'Виски' },
  { value: 'Occiput', label: 'Затылок' },
  { value: 'Other', label: 'Другое' },
]

function isValidDateOnly(value: string): boolean {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value)

  if (!match) {
    return false
  }

  const year = Number(match[1])
  const month = Number(match[2])
  const day = Number(match[3])

  const date = new Date(year, month - 1, day)

  return date.getFullYear() === year && date.getMonth() === month - 1 && date.getDate() === day
}

function createTimestamp(date: string, time: string): Date | null {
  if (!date || !time) {
    return null
  }

  const result = new Date(`${date}T${time}:00`)

  return Number.isNaN(result.getTime()) ? null : result
}

async function submitForm() {
  if (saving.value) {
    return
  }

  errorMessage.value = ''

  const selectedLocation = painLocation.value

  // Обязательные поля
  if (!startDate.value || !endDate.value || !selectedLocation) {
    errorMessage.value = 'Заполните обязательные поля.'
    return
  }

  if (!isValidDateOnly(startDate.value) || !isValidDateOnly(endDate.value)) {
    errorMessage.value = 'Укажите корректные даты приступа.'
    return
  }

  if (endDate.value < startDate.value) {
    errorMessage.value = 'Дата окончания не может быть раньше даты начала.'
    return
  }

  const hasInvalidMedicationDate = medications.value.some(
    (medication) =>
      !medication.takenDate ||
      medication.takenDate < startDate.value ||
      medication.takenDate > endDate.value,
  )
  if (hasInvalidMedicationDate) {
    errorMessage.value = 'Укажите дату каждого приёма препарата в пределах периода приступа.'
    return
  }

  // Точное время необязательно
  const startDateTime = startTime.value ? createTimestamp(startDate.value, startTime.value) : null

  const endDateTime = endTime.value ? createTimestamp(endDate.value, endTime.value) : null

  if (startTime.value && !startDateTime) {
    errorMessage.value = 'Укажите корректное время начала.'
    return
  }

  if (endTime.value && !endDateTime) {
    errorMessage.value = 'Укажите корректное время окончания.'
    return
  }

  if (startDateTime && endDateTime && endDateTime.getTime() < startDateTime.getTime()) {
    errorMessage.value = 'Время окончания не может быть раньше времени начала.'
    return
  }

  // Проверка интенсивности
  if (!Number.isInteger(intensity.value) || intensity.value < 1 || intensity.value > 10) {
    errorMessage.value = 'Интенсивность должна быть от 1 до 10.'
    return
  }

  // Формирование запроса
  const data: SaveMigraineAttackRequest = {
    startDate: startDate.value,
    endDate: endDate.value,

    startAt: startDateTime ? startDateTime.toISOString() : null,

    endAt: endDateTime ? endDateTime.toISOString() : null,

    intensity: intensity.value,
    painLocation: selectedLocation,

    painLocationDescription: painLocationDescription.value.trim() || null,

    notes: notes.value.trim() || null,

    symptoms: symptoms.value,
    triggers: triggers.value,
    medications: medications.value,
  }

  saving.value = true

  try {
    await createMigraineAttack(data)

    await router.push({
      name: 'migraine-attacks',
    })
  } catch (error) {
    errorMessage.value = error instanceof Error ? error.message : 'Не удалось сохранить приступ.'
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <div class="create-page">
    <header class="page-header">
      <RouterLink to="/migraine-attacks" class="back-link"> ← К дневнику приступов </RouterLink>

      <span class="eyebrow">ДНЕВНИК ЗДОРОВЬЯ</span>

      <h1>Новый приступ мигрени</h1>

      <p>Укажите сведения о приступе. После сохранения запись появится в вашем дневнике.</p>
    </header>

    <form class="attack-form" @submit.prevent="submitForm">
      <!-- Даты и время -->
      <section class="form-section">
        <h2>Даты приступа</h2>

        <p class="section-description">Укажите день начала и окончания приступа.</p>

        <div class="form-grid">
          <div class="form-field">
            <label for="startDate"> Дата начала * </label>

            <input
              id="startDate"
              v-model="startDate"
              type="date"
              :max="endDate || undefined"
              :disabled="saving"
              required
            />
          </div>

          <div class="form-field">
            <label for="endDate"> Дата окончания * </label>

            <input
              id="endDate"
              v-model="endDate"
              type="date"
              :min="startDate || undefined"
              :disabled="saving"
              required
            />
          </div>
        </div>

        <div class="optional-time">
          <h3>Точное время</h3>

          <p>
            Если вы знаете точное время начала или окончания, укажите его. Если не знаете, оставьте
            поля пустыми.
          </p>

          <div class="form-grid">
            <div class="form-field">
              <label for="startTime"> Время начала </label>

              <input id="startTime" v-model="startTime" type="time" step="60" :disabled="saving" />
            </div>

            <div class="form-field">
              <label for="endTime"> Время окончания </label>

              <input id="endTime" v-model="endTime" type="time" step="60" :disabled="saving" />
            </div>
          </div>
        </div>
      </section>

      <!-- Характеристики боли -->
      <section class="form-section">
        <h2>Характеристики боли</h2>

        <div class="form-field">
          <label for="intensity">
            Интенсивность боли *
            <strong>{{ intensity }}/10</strong>
          </label>

          <input
            id="intensity"
            v-model.number="intensity"
            type="range"
            min="1"
            max="10"
            step="1"
            :disabled="saving"
          />

          <div class="range-labels">
            <span>Слабая</span>
            <span>Очень сильная</span>
          </div>
        </div>

        <div class="form-field">
          <label for="painLocation"> Локализация боли * </label>

          <select id="painLocation" v-model="painLocation" :disabled="saving" required>
            <option value="" disabled>Выберите локализацию</option>

            <option v-for="location in painLocations" :key="location.value" :value="location.value">
              {{ location.label }}
            </option>
          </select>
        </div>

        <div class="form-field">
          <label for="locationDescription"> Дополнительное описание боли </label>

          <textarea
            id="locationDescription"
            v-model="painLocationDescription"
            rows="3"
            maxlength="500"
            :disabled="saving"
            placeholder="Например: пульсирующая боль в левом виске"
          ></textarea>
        </div>
      </section>

      <!-- Симптомы, триггеры и препараты -->
      <AttackRelatedFields
        v-model:symptoms="symptoms"
        v-model:triggers="triggers"
        v-model:medications="medications"
        :start-date="startDate"
        :end-date="endDate || startDate"
        :disabled="saving"
      />

      <!-- Заметки -->
      <section class="form-section">
        <h2>Дополнительные заметки</h2>

        <div class="form-field">
          <label for="notes"> Комментарий к приступу </label>

          <textarea
            id="notes"
            v-model="notes"
            rows="5"
            maxlength="4000"
            :disabled="saving"
            placeholder="Опишите обстоятельства приступа, самочувствие и другие наблюдения..."
          ></textarea>
        </div>
      </section>

      <!-- Ошибка -->
      <div v-if="errorMessage" class="error-message" role="alert">
        {{ errorMessage }}
      </div>

      <!-- Действия -->
      <div class="form-actions">
        <RouterLink to="/migraine-attacks" class="cancel-button"> Отмена </RouterLink>

        <button type="submit" class="save-button" :disabled="saving">
          {{ saving ? 'Сохранение...' : 'Сохранить приступ' }}
        </button>
      </div>
    </form>
  </div>
</template>

<style scoped>
.create-page {
  width: 100%;
  max-width: 950px;
}

.page-header {
  margin-bottom: 30px;
}

.back-link {
  display: inline-block;
  margin-bottom: 20px;
  color: #6554bc;
  text-decoration: none;
  font-weight: 500;
}

.back-link:hover {
  text-decoration: underline;
}

.eyebrow {
  display: block;
  color: #6554bc;
  font-size: 12px;
  font-weight: 700;
  letter-spacing: 1px;
}

h1 {
  margin: 12px 0;
  color: #252e45;
  font-size: clamp(26px, 3vw, 36px);
  line-height: 1.25;
}

.page-header p,
.section-description,
.optional-time p {
  color: #737b8e;
  line-height: 1.6;
}

.attack-form {
  display: flex;
  flex-direction: column;
  gap: 22px;
}

.form-section {
  padding: 30px;
  background: white;
  border: 1px solid #e9eaf0;
  border-radius: 16px;
}

.form-section h2 {
  margin: 0 0 18px;
  color: #252e45;
  font-size: 21px;
}

.section-description {
  margin: -5px 0 24px;
}

.form-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 20px;
}

.form-field {
  display: flex;
  flex-direction: column;
  gap: 10px;
  margin-bottom: 22px;
}

.form-field:last-child {
  margin-bottom: 0;
}

.form-field label {
  display: flex;
  justify-content: space-between;
  color: #303950;
  font-size: 14px;
  font-weight: 600;
}

.form-field label strong {
  color: #6554bc;
}

.optional-time {
  margin-top: 30px;
  padding-top: 25px;
  border-top: 1px solid #e9e0f2;
}

.optional-time h3 {
  margin: 0 0 8px;
  color: #303950;
  font-size: 17px;
}

.optional-time p {
  margin: 0 0 20px;
}

input[type='date'],
input[type='time'],
select,
textarea {
  width: 100%;
  min-width: 0;
  padding: 13px 15px;
  border: 1px solid #d9ddea;
  border-radius: 10px;
  background: #fff;
  color: #252e45;
  font: inherit;
}

input:focus,
select:focus,
textarea:focus {
  outline: 2px solid #c5baf9;
  outline-offset: 1px;
}

textarea {
  resize: vertical;
  line-height: 1.6;
}

input[type='range'] {
  width: 100%;
  accent-color: #6554bc;
  cursor: pointer;
}

.range-labels {
  display: flex;
  justify-content: space-between;
  color: #8a90a2;
  font-size: 12px;
}

.error-message {
  padding: 16px 20px;
  border: 1px solid #f3c3c3;
  border-radius: 10px;
  background: #fff1f1;
  color: #ba3232;
  line-height: 1.5;
}

.form-actions {
  display: flex;
  justify-content: flex-end;
  align-items: center;
  gap: 16px;
  margin-bottom: 30px;
}

.cancel-button,
.save-button {
  display: inline-flex;
  justify-content: center;
  align-items: center;
  padding: 13px 22px;
  border-radius: 10px;
  font: inherit;
  font-weight: 600;
  text-decoration: none;
  cursor: pointer;
}

.cancel-button {
  color: #6554bc;
  background: white;
  border: 1px solid #ded9f5;
}

.cancel-button:hover {
  background: #f0edfc;
}

.save-button {
  color: white;
  background: #6554bc;
  border: 1px solid #6554bc;
}

.save-button:hover:not(:disabled) {
  background: #5140a8;
}

.save-button:disabled {
  opacity: 0.6;
  cursor: not-allowed;
}

@media (max-width: 800px) {
  .form-grid {
    grid-template-columns: 1fr;
  }

  .form-section {
    padding: 22px;
  }

  .form-actions {
    flex-direction: column-reverse;
    align-items: stretch;
  }

  .cancel-button,
  .save-button {
    width: 100%;
  }
}
</style>
