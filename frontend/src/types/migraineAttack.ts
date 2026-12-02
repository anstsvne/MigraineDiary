import type { VitalMeasurement } from './vitalMeasurement'

// Значения должны совпадать со строковой сериализацией enum на сервере.
export type PainLocation =
  | 'LeftSide'
  | 'RightSide'
  | 'BothSides'
  | 'Forehead'
  | 'Temples'
  | 'Occiput'
  | 'Other'

export type MedicationEffectiveness =
  | 'NotAssessed'
  | 'Helped'
  | 'PartiallyHelped'
  | 'DidNotHelp'

export interface AttackSymptomRequest {
  symptomId: string
  description?: string | null
}

export interface AttackTriggerRequest {
  triggerId: string
  description?: string | null
}

export interface AttackMedicationRequest {
  // При редактировании существующего приступа ID приёма необходимо сохранять.
  id?: string | null
  medicationId: string
  dosage?: string | null
  // Календарная дата приёма (YYYY-MM-DD). Для старых записей может быть неизвестна.
  takenDate?: string | null
  // Точное время приёма необязательно.
  takenAt?: string | null
  effectiveness?: MedicationEffectiveness | null
}

export interface SaveMigraineAttackRequest {
  startDate: string
  endDate: string
  startAt: string | null
  endAt: string | null
  intensity: number
  painLocation: PainLocation
  painLocationDescription?: string | null
  notes?: string | null
  symptoms?: AttackSymptomRequest[]
  triggers?: AttackTriggerRequest[]
  medications?: AttackMedicationRequest[]
}

export interface AttackSymptomResponse {
  symptomId: string
  name: string
  description: string | null
}

export interface AttackTriggerResponse {
  triggerId: string
  name: string
  description: string | null
}

export interface AttackMedicationResponse {
  id: string
  medicationId: string
  name: string
  dosage: string | null
  takenDate: string | null
  takenAt: string | null
  effectiveness: MedicationEffectiveness
}

export interface MigraineAttack {
  id: string
  startDate: string
  endDate: string
  startAt: string | null
  endAt: string | null
  durationMinutes: number | null
  durationDays: number
  intensity: number
  painLocation: PainLocation
  painLocationDescription: string | null
  notes: string | null
  createdAt: string
  symptoms: AttackSymptomResponse[]
  triggers: AttackTriggerResponse[]
  medications: AttackMedicationResponse[]
  // null = не загружены (например, в истории); [] = загружены, но отсутствуют.
  vitalMeasurements: VitalMeasurement[] | null
}

export interface MigraineAttackFilter {
  page?: number
  pageSize?: number
  // Устаревшая фильтрация по timestamp, оставлена для совместимости.
  from?: string
  to?: string
  // Календарные даты включительно, формат YYYY-MM-DD.
  fromDate?: string
  toDate?: string
  minIntensity?: number
  maxIntensity?: number
  minDurationMinutes?: number
  maxDurationMinutes?: number
  sortBy?: string
  sortDirection?: 'asc' | 'desc'
  painLocation?: PainLocation
  symptomId?: string
  triggerId?: string
  medicationId?: string
}

export interface PagedResponse<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

export interface StatisticsItem {
  id: string
  name: string
  count: number
}

export interface IntensityDistributionItem {
  intensity: number
  count: number
}

export interface MigraineAttackDailyTrendItem {
  date: string
  attackCount: number
  averageIntensity: number
  maxIntensity: number
  knownDurationAttackCount: number
  averageDurationMinutes: number | null
  maxDurationMinutes: number | null
}

export interface MedicationEffectivenessStatisticsItem {
  medicationId: string
  medicationName: string
  effectiveness: MedicationEffectiveness
  count: number
}

export interface MigraineAttackStatistics {
  attackCount: number
  migraineDaysCount: number
  averageIntensity: number
  minIntensity: number | null
  maxIntensity: number | null
  averageDurationMinutes: number | null
  maxDurationMinutes: number | null
  knownDurationAttackCount: number
  unknownDurationAttackCount: number
  intensityDistribution: IntensityDistributionItem[]
  dailyTrend: MigraineAttackDailyTrendItem[]
  symptoms: StatisticsItem[]
  triggers: StatisticsItem[]
  medications: StatisticsItem[]
  medicationEffectiveness: MedicationEffectivenessStatisticsItem[]
}

export interface MigraineAttackCalendarDay {
  date: string
  attackCount: number
  maxIntensity: number
  attackIds: string[]
}

export interface MigraineAttackCalendar {
  from: string
  to: string
  days: MigraineAttackCalendarDay[]
}
