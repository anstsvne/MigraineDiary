export interface CalendarRange {
  from: string
  to: string
}
interface Attack {
  id: string
  startDate: string
  endDate: string
  intensity: number
}
interface Measurement {
  id: string
  measuredAt: string
  migraineAttackId: string | null
  systolicPressure: number
  diastolicPressure: number
  pulse: number
}
export function dateKey(date: Date): string {
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`
}
export function addDays(day: string, count: number): string {
  const date = new Date(`${day}T00:00:00`)
  date.setDate(date.getDate() + count)
  return dateKey(date)
}
export function addMonths(day: string, count: number): string {
  const date = new Date(`${day}T00:00:00`)
  const originalDay = date.getDate()
  date.setDate(1)
  date.setMonth(date.getMonth() + count)
  date.setDate(Math.min(originalDay, new Date(date.getFullYear(), date.getMonth() + 1, 0).getDate()))
  return dateKey(date)
}
export function validDay(day: string): boolean {
  return /^\d{4}-\d{2}-\d{2}$/.test(day) && dateKey(new Date(`${day}T00:00:00`)) === day
}
export function timestampPeriod(range: CalendarRange | null): { from?: string; to?: string } {
  if (!range) return {}
  const start = new Date(`${range.from}T00:00:00`)
  const end = new Date(`${addDays(range.to, 1)}T00:00:00`)
  return { from: start.toISOString(), to: new Date(end.getTime() - 1).toISOString().replace(/\.999Z$/, '.999999Z') }
}
export function mergedAttackDays(attacks: Attack[], range: CalendarRange): CalendarRange[] {
  const intervals = attacks.map(a => ({ from: a.startDate > range.from ? a.startDate : range.from, to: a.endDate < range.to ? a.endDate : range.to }))
    .filter(x => x.from <= x.to).sort((a, b) => a.from.localeCompare(b.from))
  const result: CalendarRange[] = []
  for (const interval of intervals) {
    const last = result[result.length - 1]
    if (last && interval.from <= addDays(last.to, 1)) {
      if (interval.to > last.to) last.to = interval.to
    } else result.push({ ...interval })
  }
  return result
}
function inclusiveDays(range: CalendarRange): number {
  return Math.round((Date.parse(range.to + 'T00:00:00Z') - Date.parse(range.from + 'T00:00:00Z')) / 86400000) + 1
}
export function summarize(rows: Measurement[]) {
  const count = rows.length
  const days = new Set(rows.map(m => dateKey(new Date(m.measuredAt)))).size
  const totals = rows.reduce((a, m) => ({ systolic: a.systolic + m.systolicPressure, diastolic: a.diastolic + m.diastolicPressure, pulse: a.pulse + m.pulse }), { systolic: 0, diastolic: 0, pulse: 0 })
  return { count, days, systolic: count ? totals.systolic / count : null, diastolic: count ? totals.diastolic / count : null, pulse: count ? totals.pulse / count : null }
}
export function analyze(attacks: Attack[], measurements: Measurement[], range: CalendarRange) {
  const intervals = mergedAttackDays(attacks, range)
  const rows = measurements.filter(m => { const day = dateKey(new Date(m.measuredAt)); return day >= range.from && day <= range.to })
    .sort((a, b) => Date.parse(a.measuredAt) - Date.parse(b.measuredAt))
  const withAttack: Measurement[] = []
  const withoutAttack: Measurement[] = []
  const daily = new Map<string, Measurement[]>()
  let cursor = 0
  for (const m of rows) {
    const day = dateKey(new Date(m.measuredAt))
    while (cursor < intervals.length && intervals[cursor]!.to < day) cursor++
    const interval = intervals[cursor]
    ;(interval && interval.from <= day && day <= interval.to ? withAttack : withoutAttack).push(m)
    const bucket = daily.get(day) ?? []
    bucket.push(m)
    daily.set(day, bucket)
  }
  const attackById = new Map(attacks.map(a => [a.id, a]))
  const linked = rows.filter(m => m.migraineAttackId !== null)
  const unlinked = rows.filter(m => m.migraineAttackId === null)
  const intensityBuckets = new Map<number, { rows: Measurement[]; attackIds: Set<string> }>()
  let unmatchedLinks = 0
  for (const m of linked) {
    const attack = attackById.get(m.migraineAttackId!)
    if (!attack) { unmatchedLinks++; continue }
    const bucket = intensityBuckets.get(attack.intensity) ?? { rows: [], attackIds: new Set<string>() }
    bucket.rows.push(m)
    bucket.attackIds.add(attack.id)
    intensityBuckets.set(attack.intensity, bucket)
  }
  return {
    attackCount: attacks.filter(a => a.startDate <= range.to && a.endDate >= range.from).length,
    migraineDays: intervals.reduce((n, r) => n + inclusiveDays(r), 0),
    intervals,
    withAttack: summarize(withAttack), withoutAttack: summarize(withoutAttack),
    linked: summarize(linked), unlinked: summarize(unlinked), unmatchedLinks,
    intensity: [...intensityBuckets.entries()].sort(([a], [b]) => a - b).map(([intensity, bucket]) => ({ intensity, attackCount: bucket.attackIds.size, ...summarize(bucket.rows) })),
    daily: [...daily.entries()].map(([day, items]) => ({ day, ...summarize(items) })),
    total: rows.length,
  }
}
