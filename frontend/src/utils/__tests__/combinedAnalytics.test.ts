import { describe, expect, it } from 'vitest'
import { addDays, addMonths, validDay, dateKey, timestampPeriod, mergedAttackDays, summarize, analyze } from '../combinedAnalytics'

const range = { from: '2026-11-12', to: '2026-11-15' }
const attack = (id: string, startDate: string, endDate: string, intensity = 5) => ({ id, startDate, endDate, intensity })
const measurement = (id: string, day: string, migraineAttackId: string | null = null, systolicPressure = 120) => ({
  id, measuredAt: new Date(`${day}T12:00:00`).toISOString(), migraineAttackId, systolicPressure, diastolicPressure: 80, pulse: 70,
})
const attacks = [attack('a', '2026-11-12', '2026-11-13'), attack('b', '2026-11-13', '2026-11-14')]
const rows = [measurement('1', '2026-11-12', 'a'), measurement('2', '2026-11-14'), measurement('3', '2026-11-15', null, 140), measurement('4', '2026-11-16')]

describe('calendar and combined analytics', () => {
  it('formats local dates', () => expect(dateKey(new Date(2026, 0, 2))).toBe('2026-01-02'))
  it('adds days across month boundary', () => expect(addDays('2026-01-31', 1)).toBe('2026-02-01'))
  it('subtracts days across year boundary', () => expect(addDays('2026-01-01', -1)).toBe('2025-12-31'))
  it('clamps month addition', () => expect(addMonths('2026-01-31', 1)).toBe('2026-02-28'))
  it('handles leap year', () => expect(addMonths('2024-01-31', 1)).toBe('2024-02-29'))
  it('validates leap day', () => expect(validDay('2024-02-29')).toBe(true))
  it('rejects invalid day', () => expect(validDay('2026-02-29')).toBe(false))
  it('returns no bounds for all time', () => expect(timestampPeriod(null)).toEqual({}))
  it('converts local calendar bounds to UTC', () => {
    const bounds = timestampPeriod(range)
    expect(bounds.from).toBe(new Date('2026-11-12T00:00:00').toISOString())
    expect(bounds.to).toBe(new Date(new Date('2026-11-16T00:00:00').getTime() - 1).toISOString().replace(/\.999Z$/, '.999999Z'))
  })
  it('merges overlapping attacks', () => expect(mergedAttackDays(attacks, range)).toEqual([{ from: '2026-11-12', to: '2026-11-14' }]))
  it('clips attacks to range', () => expect(mergedAttackDays([attack('a', '2026-11-01', '2026-11-20')], range)).toEqual([range]))
  it('returns null averages for empty data', () => expect(summarize([])).toEqual({ count: 0, days: 0, systolic: null, diastolic: null, pulse: null }))
  it('calculates averages and distinct days', () => expect(summarize([rows[0]!, measurement('5', '2026-11-12', null, 140)])).toEqual({ count: 2, days: 1, systolic: 130, diastolic: 80, pulse: 70 }))
  it('counts unique migraine days and filters measurements', () => expect(analyze(attacks, rows, range)).toMatchObject({ attackCount: 2, migraineDays: 3, total: 3 }))
  it('distinguishes calendar coincidence from explicit links', () => expect(analyze(attacks, rows, range)).toMatchObject({ withAttack: { count: 2 }, withoutAttack: { count: 1 }, linked: { count: 1 }, unlinked: { count: 2 }, intensity: [{ intensity: 5, attackCount: 1, count: 1 }] }))
  it('counts unmatched links', () => expect(analyze([], [measurement('1', '2026-11-12', 'missing')], range).unmatchedLinks).toBe(1))
})
