/** The keyboard focus ring every interactive element uses. */
export const focusRing =
  'focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-accent'

/** The primary action on a form. */
export const primaryButtonClass = `inline-flex items-center justify-center gap-2 rounded-md bg-accent px-4 py-2 font-medium text-on-accent hover:opacity-90 ${focusRing} disabled:opacity-60`

/** Other actions: outlined. Also fits a link styled as a button. */
export const secondaryButtonClass = `inline-flex items-center justify-center gap-2 rounded-md border border-control px-4 py-2 font-medium hover:bg-subtle ${focusRing} disabled:opacity-60`

/**
 * A square button showing only an icon; it needs an aria-label (and a title for mouse users). aria-pressed="true"
 * shows in the accent colour.
 */
export const iconButtonClass = `inline-flex size-9 shrink-0 items-center justify-center rounded-md text-muted hover:bg-subtle hover:text-ink aria-pressed:text-accent aria-pressed:[&_svg]:fill-current aria-expanded:bg-subtle aria-expanded:text-ink ${focusRing} disabled:opacity-60`

/** Text inputs and selects. */
export const inputClass = `rounded-md border border-control bg-page px-3 py-2 ${focusRing}`
