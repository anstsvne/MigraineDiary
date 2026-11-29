export type BodyPosition = 'Sitting' | 'Standing' | 'Lying'

export interface VitalMeasurement {
  id: string
  migraineAttackId: string | null
  bodyPosition: BodyPosition | null
  systolicPressure: number
  diastolicPressure: number
  pulse: number
  measuredAt: string
  notes: string | null
  createdAt: string
}

export interface SaveVitalMeasurementRequest {
  systolicPressure: number
  diastolicPressure: number
  pulse: number
  measuredAt: string
  notes?: string | null
  // Для PUT: отсутствие поля сохраняет связь/положение, null очищает.
  migraineAttackId?: string | null
  bodyPosition?: BodyPosition | null
}

export interface VitalMeasurementPagination {
  page?: number
  pageSize?: number
}

export interface VitalMeasurementFilter extends VitalMeasurementPagination {
  from?: string
  to?: string
  fromDate?: string
  toDate?: string
  minSystolicPressure?: number
  maxSystolicPressure?: number
  minDiastolicPressure?: number
  maxDiastolicPressure?: number
  minPulse?: number
  maxPulse?: number
  migraineAttackId?: string
  hasMigraineAttack?: boolean
  bodyPosition?: BodyPosition
  sortBy?: string
  sortDirection?: 'asc' | 'desc'
}

export interface VitalMeasurementStatisticsPeriod {
  from?: string
  to?: string
  fromDate?: string
  toDate?: string
}

export interface VitalMeasurementStatistics {
  measurementCount: number
  averageSystolicPressure: number | null
  minSystolicPressure: number | null
  maxSystolicPressure: number | null
  averageDiastolicPressure: number | null
  minDiastolicPressure: number | null
  maxDiastolicPressure: number | null
  averagePulse: number | null
  minPulse: number | null
  maxPulse: number | null
}
