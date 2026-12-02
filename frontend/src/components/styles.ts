const focusRing = 'focus:outline-2 focus:outline-offset-2 focus:outline-ink'

/** The primary action on a form. */
export const primaryButtonClass = `rounded bg-ink px-4 py-2 font-medium text-on-ink ${focusRing} disabled:opacity-60`

/** Other actions: outlined. Also fits a link styled as a button. */
export const secondaryButtonClass = `rounded border border-ink px-4 py-2 font-medium ${focusRing} disabled:opacity-60`

/** Compact buttons next to content, such as an article's actions. */
export const smallButtonClass = `rounded border border-control px-3 py-1 text-sm ${focusRing} disabled:opacity-60`

/** Text inputs and selects. */
export const inputClass = `rounded border border-control bg-page px-3 py-2 ${focusRing}`
