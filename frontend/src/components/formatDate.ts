const mediumDate = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium' })

/** A server timestamp as a short date in the user's locale, e.g. "Oct 8, 2025". */
export function formatDate(iso: string): string {
  return mediumDate.format(new Date(iso))
}
