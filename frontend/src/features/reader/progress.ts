/** Where the article body sits on the page, in document coordinates (CSS pixels). */
export interface BodyLayout {
  top: number
  height: number
}

/**
 * How much of the body has come into view, 0–100: the part above the bottom edge of the window. 100 means the
 * reader reached the end.
 */
export function progressAt(scrollY: number, viewportHeight: number, body: BodyLayout): number {
  if (body.height <= 0) return 0
  const seen = (scrollY + viewportHeight - body.top) / body.height
  return Math.round(Math.min(Math.max(seen, 0), 1) * 100)
}

/** The scroll position where progressAt gives `percent` again, so reopening continues where reading stopped. */
export function scrollYFor(percent: number, viewportHeight: number, body: BodyLayout): number {
  return Math.max(0, Math.round(body.top + (percent / 100) * body.height - viewportHeight))
}

export interface Throttled<T> {
  /** Runs at once when nothing ran in the last interval; otherwise keeps the latest value for the end of it. */
  push(value: T): void
  /** Runs the kept value now, if there is one. */
  flush(): void
}

/** Runs `run` at most once per `intervalMs`, always with the latest value, and never drops the last one. */
export function throttle<T>(run: (value: T) => void, intervalMs: number): Throttled<T> {
  let timer: ReturnType<typeof setTimeout> | undefined
  let pending: { value: T } | null = null

  const runPending = () => {
    if (!pending) return false
    const { value } = pending
    pending = null
    run(value)
    return true
  }
  const tick = () => {
    timer = runPending() ? setTimeout(tick, intervalMs) : undefined
  }

  return {
    push(value) {
      pending = { value }
      if (timer === undefined) tick()
    },
    flush() {
      clearTimeout(timer)
      timer = undefined
      runPending()
    },
  }
}
