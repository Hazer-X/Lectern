const focusRing = 'focus:outline-2 focus:outline-offset-2 focus:outline-slate-900'

/** The primary action on a form. */
export const primaryButtonClass = `rounded bg-slate-900 px-4 py-2 font-medium text-white ${focusRing} disabled:opacity-60`

/** Other actions: outlined. Also fits a link styled as a button. */
export const secondaryButtonClass = `rounded border border-slate-900 px-4 py-2 font-medium ${focusRing} disabled:opacity-60`

/** Text inputs and selects. */
export const inputClass = `rounded border border-slate-400 px-3 py-2 ${focusRing}`
