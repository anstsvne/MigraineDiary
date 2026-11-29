import { apiRequest } from './http'

import type { PagedResponse } from '@/types/migraineAttack'
import type {
  VitalMeasurement,
  SaveVitalMeasurementRequest,
  VitalMeasurementFilter,
  VitalMeasurementStatistics,
  VitalMeasurementStatisticsPeriod,
} from '@/types/vitalMeasurement'

const endpoint = '/vital-measurements'

function buildQueryString(params: object): string {
  const values = new URLSearchParams()
  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== null && value !== '') {
      values.set(key, String(value))
    }
  }
  const query = values.toString()
  return query ? `?${query}` : ''
}

export function getVitalMeasurements(filter: VitalMeasurementFilter = {}) {
  return apiRequest<PagedResponse<VitalMeasurement>>(`${endpoint}${buildQueryString(filter)}`)
}

export function getVitalMeasurementById(id: string) {
  return apiRequest<VitalMeasurement>(`${endpoint}/${encodeURIComponent(id)}`)
}

export function createVitalMeasurement(data: SaveVitalMeasurementRequest) {
  return apiRequest<VitalMeasurement>(endpoint, {
    method: 'POST',
    body: JSON.stringify(data),
  })
}

export function updateVitalMeasurement(id: string, data: SaveVitalMeasurementRequest) {
  return apiRequest<VitalMeasurement>(`${endpoint}/${encodeURIComponent(id)}`, {
    method: 'PUT',
    body: JSON.stringify(data),
  })
}

export function deleteVitalMeasurement(id: string) {
  return apiRequest<void>(`${endpoint}/${encodeURIComponent(id)}`, {
    method: 'DELETE',
  })
}

export function getVitalMeasurementStatistics(period: VitalMeasurementStatisticsPeriod = {}) {
  return apiRequest<VitalMeasurementStatistics>(
    `${endpoint}/statistics${buildQueryString(period)}`,
  )
}
