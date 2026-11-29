import { apiRequest } from './http'

import type {
  MigraineAttack,
  MigraineAttackCalendar,
  MigraineAttackFilter,
  MigraineAttackStatistics,
  PagedResponse,
  SaveMigraineAttackRequest,
} from '@/types/migraineAttack'

function buildQueryString(params: object): string {
  const searchParams = new URLSearchParams()

  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== null && value !== '') {
      searchParams.set(key, String(value))
    }
  }

  const query = searchParams.toString()
  return query ? `?${query}` : ''
}

export function getMigraineAttacks(filter: MigraineAttackFilter = {}) {
  return apiRequest<PagedResponse<MigraineAttack>>(`/migraine-attacks${buildQueryString(filter)}`)
}

export function getMigraineAttackById(id: string) {
  return apiRequest<MigraineAttack>(`/migraine-attacks/${encodeURIComponent(id)}`)
}

export function createMigraineAttack(data: SaveMigraineAttackRequest) {
  return apiRequest<MigraineAttack>('/migraine-attacks', {
    method: 'POST',
    body: JSON.stringify(data),
  })
}

export function updateMigraineAttack(id: string, data: SaveMigraineAttackRequest) {
  return apiRequest<MigraineAttack>(`/migraine-attacks/${encodeURIComponent(id)}`, {
    method: 'PUT',
    body: JSON.stringify(data),
  })
}

export function deleteMigraineAttack(id: string) {
  return apiRequest<void>(`/migraine-attacks/${encodeURIComponent(id)}`, {
    method: 'DELETE',
  })
}

export type MigraineAttackStatisticsPeriod = Pick<
  MigraineAttackFilter, 'from' | 'to' | 'fromDate' | 'toDate'
>

export function getMigraineAttackStatistics(period: MigraineAttackStatisticsPeriod = {}) {
  return apiRequest<MigraineAttackStatistics>(
    `/migraine-attacks/statistics${buildQueryString(period)}`,
  )
}

// Сервер ожидает DateOnly, а не timestamp.
export function getMigraineAttackCalendar(from: string, to: string) {
  return apiRequest<MigraineAttackCalendar>(
    `/migraine-attacks/calendar${buildQueryString({ from, to })}`,
  )
}
