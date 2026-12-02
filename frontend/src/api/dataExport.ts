import { apiDownload } from './http'

export interface ExportRange {
  from: string
  to: string
}

// Keep the original local offset: the server uses it to select attack dates,
// and converts the same boundaries to UTC for vital measurements.
export function localBoundary(day: string, end: boolean): string {
  const date = new Date(`${day}T${end ? '23:59:59.999' : '00:00:00.000'}`)
  const offset = -date.getTimezoneOffset()
  if (!Number.isFinite(date.getTime()) || !/^\d{4}-\d{2}-\d{2}$/.test(day)) {
    throw new Error('Некорректная дата экспорта.')
  }
  const pad = (n: number) => String(n).padStart(2, '0')
  const actualDay = `${String(date.getFullYear()).padStart(4, '0')}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`
  if (actualDay !== day || date.getFullYear() < 1) throw new Error('Некорректная дата экспорта.')
  const fraction = end ? '999999' : '000000'
  return `${day}T${pad(date.getHours())}:${pad(date.getMinutes())}:${pad(date.getSeconds())}.${fraction}${offset < 0 ? '-' : '+'}${pad(Math.floor(Math.abs(offset) / 60))}:${pad(Math.abs(offset) % 60)}`
}

export function exportQuery(range: ExportRange | null): string {
  if (!range) return ''
  if (range.from > range.to) throw new Error('Начало периода не может быть позже окончания.')
  const query = new URLSearchParams({ from: localBoundary(range.from, false), to: localBoundary(range.to, true) })
  return `?${query.toString()}`
}

export async function downloadDiaryArchive(range: ExportRange | null, signal?: AbortSignal): Promise<Blob> {
  const blob = await apiDownload(`/data-export${exportQuery(range)}`, { signal })
  const signature = new Uint8Array(await blob.slice(0, 4).arrayBuffer())
  if (signature.length !== 4 || signature[0] !== 0x50 || signature[1] !== 0x4b || signature[2] !== 0x03 || signature[3] !== 0x04) {
    throw new Error('Сервер не вернул ожидаемый ZIP-архив. Повторите попытку.')
  }
  return blob
}
