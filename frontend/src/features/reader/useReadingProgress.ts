import { useQueryClient } from '@tanstack/react-query'
import { useLayoutEffect, useRef, type RefObject } from 'react'
import { saveProgress, type ArticleSummary } from '../articles/api'
import { progressAt, scrollYFor, throttle, type BodyLayout } from './progress'

/** At most one progress save per this many milliseconds while scrolling. */
export const progressSaveInterval = 2000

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
  const { id } = article
  // The value the server has; null after a failed save, so the next position is sent whatever it is.
  const lastSaved = useRef<number | null>(article.progressPercent)

  // A layout effect, so the reader never sees the top of the article flash before the jump.
  useLayoutEffect(() => {
    const element = body.current
    if (!element) return
    const layout = (): BodyLayout => {
      const rect = element.getBoundingClientRect()
      return { top: rect.top + window.scrollY, height: rect.height }
    }

    const start = lastSaved.current ?? 0
    const resume = start > 0 && start < 100
    window.scrollTo(0, resume ? scrollYFor(start, window.innerHeight, layout()) : 0)

    const saves = throttle((percent: number) => {
      if (percent === lastSaved.current) return
      lastSaved.current = percent
      saveProgress(queryClient, id, percent).catch(() => {
        // Progress is a convenience: a failed save is retried with the next scroll rather than interrupting reading.
        lastSaved.current = null
      })
    }, progressSaveInterval)

    const onScroll = () => saves.push(progressAt(window.scrollY, window.innerHeight, layout()))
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
}
