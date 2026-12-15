export function formatPhone(e164: string) {
  const match = /^\+996(\d{3})(\d{3})(\d{3})$/.exec(e164)
  return match ? `+996 ${match[1]} ${match[2]} ${match[3]}` : e164
}

const dateTime = new Intl.DateTimeFormat('ru-RU', { dateStyle: 'short', timeStyle: 'short' })
const dateOnly = new Intl.DateTimeFormat('ru-RU', { dateStyle: 'short', timeZone: 'UTC' })

export const formatDateTime = (iso: string | null) => (iso ? dateTime.format(new Date(iso)) : '—')

/** "1998-05-20" -> "20.05.1998" */
export const formatDate = (iso: string | null) => (iso ? dateOnly.format(new Date(`${iso}T00:00:00Z`)) : '—')
