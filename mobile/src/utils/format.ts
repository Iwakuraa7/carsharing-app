/** "+996555123456" -> "+996 555 123 456" */
export function formatPhone(e164: string): string {
  const match = /^\+996(\d{3})(\d{3})(\d{3})$/.exec(e164);
  return match ? `+996 ${match[1]} ${match[2]} ${match[3]}` : e164;
}

/** Keeps only digits and inserts dots as the user types: "20051998" -> "20.05.1998". */
export function maskDate(input: string): string {
  const digits = input.replace(/\D/g, '').slice(0, 8);
  const parts = [digits.slice(0, 2), digits.slice(2, 4), digits.slice(4, 8)].filter(Boolean);
  return parts.join('.');
}

/** "20.05.1998" -> "1998-05-20", or null if it isn't a real calendar date. */
export function parseDate(ddmmyyyy: string): string | null {
  const match = /^(\d{2})\.(\d{2})\.(\d{4})$/.exec(ddmmyyyy);
  if (!match) return null;
  const [, dd, mm, yyyy] = match;
  const date = new Date(Date.UTC(Number(yyyy), Number(mm) - 1, Number(dd)));
  const valid =
    date.getUTCFullYear() === Number(yyyy) &&
    date.getUTCMonth() === Number(mm) - 1 &&
    date.getUTCDate() === Number(dd);
  return valid ? `${yyyy}-${mm}-${dd}` : null;
}

/** "1998-05-20" -> "20.05.1998" */
export function isoToDisplayDate(iso: string | null): string {
  if (!iso) return '';
  const [yyyy, mm, dd] = iso.split('-');
  return `${dd}.${mm}.${yyyy}`;
}
