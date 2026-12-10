import { describe, expect, it } from 'vitest'
import { isMeasurementWithinAttack, measuredAtWithLocalOffset } from '../vitalAttackPeriod'
import type { MigraineAttack } from '@/types/migraineAttack'

const attack = (overrides: Partial<MigraineAttack> = {}) => ({
  startDate: '2026-11-12', endDate: '2026-11-12', startAt: null, endAt: null, ...overrides,
}) as MigraineAttack
const instant = (time: string) => new Date(time).toISOString()

describe('measurement attack period', () => {
  it.each(['2026-11-12T00:00', '2026-11-12T02:00', '2026-11-12T23:59'])(
    'accepts local time %s', time => expect(isMeasurementWithinAttack(time, attack())).toBe(true),
  )
  it.each(['2026-11-11T23:59', '2026-11-13T00:00', '', 'invalid'])(
    'rejects %s', time => expect(isMeasurementWithinAttack(time, attack())).toBe(false),
  )
  it('accepts exact start boundary', () => expect(isMeasurementWithinAttack('2026-11-12T10:00', attack({ startAt: instant('2026-11-12T10:00') }))).toBe(true))
  it('rejects before exact start', () => expect(isMeasurementWithinAttack('2026-11-12T09:59', attack({ startAt: instant('2026-11-12T10:00') }))).toBe(false))
  it('rejects after exact end', () => expect(isMeasurementWithinAttack('2026-11-12T11:01', attack({ endAt: instant('2026-11-12T11:00') }))).toBe(false))
  it('preserves local date and instant with offset', () => {
    const local = '2026-11-12T02:00'
    const result = measuredAtWithLocalOffset(local)
    expect(result).toMatch(/^2026-11-12T02:00:00[+-]\d{2}:\d{2}$/)
    expect(Date.parse(result)).toBe(Date.parse(local))
  })
  it('rejects invalid timestamp', () => expect(() => measuredAtWithLocalOffset('invalid')).toThrow())
})
