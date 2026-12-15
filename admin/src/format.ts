export function formatPhone(e164: string) {
  const match = /^\+996(\d{3})(\d{3})(\d{3})$/.exec(e164)
  return match ? `+996 ${match[1]} ${match[2]} ${match[3]}` : e164
}

const dateTime = new Intl.DateTimeFormat('ru-RU', { dateStyle: 'short', timeStyle: 'short' })
const dateOnly = new Intl.DateTimeFormat('ru-RU', { dateStyle: 'short', timeZone: 'UTC' })

export const formatDateTime = (iso: string | null) => (iso ? dateTime.format(new Date(iso)) : '—')

/** "1998-05-20" -> "20.05.1998" */
export const formatDate = (iso: string | null) => (iso ? dateOnly.format(new Date(`${iso}T00:00:00Z`)) : '—')

/** 39000 tyiyn -> "390 som", 1850 -> "18.50 som" */
export function formatSom(tyiyn: number) {
  const som = tyiyn / 100
  return `${Number.isInteger(som) ? som : som.toFixed(2)} som`
}

/** 75 -> "1:15", 3725 -> "1:02:05" */
export function formatDuration(totalSeconds: number) {
  const s = Math.max(0, Math.floor(totalSeconds))
  const h = Math.floor(s / 3600)
  const m = Math.floor((s % 3600) / 60)
  const sec = String(s % 60).padStart(2, '0')
  return h > 0 ? `${h}:${String(m).padStart(2, '0')}:${sec}` : `${m}:${sec}`
}