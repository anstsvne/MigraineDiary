import type { MigraineAttack } from '@/types/migraineAttack'

// The form uses a local datetime-local value, so compare its calendar date
// before converting the instant to UTC for exact attack time boundaries.
export function isMeasurementWithinAttack(localDateTime: string, attack: MigraineAttack): boolean {
  const localDate = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/.test(localDateTime)
    ? localDateTime.slice(0, 10)
    : null
  const instant = new Date(localDateTime).getTime()

  if (!localDate || !Number.isFinite(instant)) return false
  if (localDate < attack.startDate || localDate > attack.endDate) return false

  if (attack.startAt && instant < Date.parse(attack.startAt)) return false
  if (attack.endAt && instant > Date.parse(attack.endAt)) return false
  return true
}

// Preserve the user's local calendar date/UTC offset so the backend can
// correctly enforce a date-only attack period even near local midnight.
export function measuredAtWithLocalOffset(localDateTime: string): string {
  const date = new Date(localDateTime)
  if (!Number.isFinite(date.getTime())) {
    throw new Error('Укажите корректную дату и время измерения.')
  }

  const minutes = -date.getTimezoneOffset()
  const sign = minutes >= 0 ? '+' : '-'
  const absolute = Math.abs(minutes)
  const hours = String(Math.floor(absolute / 60)).padStart(2, '0')
  const mins = String(absolute % 60).padStart(2, '0')
  const time = localDateTime.length === 16 ? `${localDateTime}:00` : localDateTime
  return `${time}${sign}${hours}:${mins}`
}
