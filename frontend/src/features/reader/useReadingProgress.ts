import { useQueryClient } from '@tanstack/react-query'
import { useLayoutEffect, useRef, type RefObject } from 'react'
import { saveProgress, type ArticleSummary } from '../articles/api'
import { progressAt, scrollYFor, throttle, type BodyLayout } from './progress'

/** At most one progress save per this many milliseconds while scrolling. */
export const progressSaveInterval = 2000

function measureBody(element: HTMLElement): BodyLayout {
  const rect = element.getBoundingClientRect()
  return { top: rect.top + window.scrollY, height: rect.height }
}

function scrollToProgress(percent: number, element: HTMLElement): void {
  const resume = percent > 0 && percent < 100
  window.scrollTo(0, resume ? scrollYFor(percent, window.innerHeight, measureBody(element)) : 0)
}

/**
 * Scrolls to where reading stopped last time (the top when unread or finished), then saves the position as the
 * reader scrolls: throttled, and once more when the page is hidden or the reader closes. Runs once per mount, so
 * the body must already show the article.
 */
export function useReadingProgress(
  article: ArticleSummary,
  body: RefObject<HTMLElement | null>,
): void {
  const queryClient = useQueryClient()
  const { id, progressPercent } = article
  // The value the server has; null after a failed save, so the next position is sent whatever it is.
  const lastSaved = useRef<number | null>(progressPercent)
  const userScrolled = useRef(false)

  // A layout effect, so the reader never sees the top of the article flash before the jump.
  useLayoutEffect(() => {
    const element = body.current
    if (!element) return

    scrollToProgress(lastSaved.current ?? 0, element)

    const saves = throttle((percent: number) => {
      if (percent === lastSaved.current) return
      lastSaved.current = percent
      saveProgress(queryClient, id, percent).catch(() => {
        // Progress is a convenience: a failed save is retried with the next scroll rather than interrupting reading.
        lastSaved.current = null
      })
    }, progressSaveInterval)

    const onScroll = () => {
      const next = progressAt(window.scrollY, window.innerHeight, measureBody(element))
      if (next === lastSaved.current) return
      userScrolled.current = true
      saves.push(next)
    }
    const onVisibilityChange = () => {
      if (document.visibilityState === 'hidden') saves.flush()
    }
    window.addEventListener('scroll', onScroll, { passive: true })
    document.addEventListener('visibilitychange', onVisibilityChange)
    return () => {
      window.removeEventListener('scroll', onScroll)
      document.removeEventListener('visibilitychange', onVisibilityChange)
      saves.flush()
    }
  }, [body, id, queryClient])

  // If the server sends a fresher progress (e.g. after booting from offline cache) before the user scrolls, jump to it.
  useLayoutEffect(() => {
    const element = body.current
    if (!element || userScrolled.current || progressPercent === lastSaved.current) return
    lastSaved.current = progressPercent
    scrollToProgress(progressPercent, element)
  }, [body, progressPercent])
}
