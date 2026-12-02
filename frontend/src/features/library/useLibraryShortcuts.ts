import { useEffect, useEffectEvent, useRef } from 'react'
import { useKeyboardShortcuts } from '../../components/useKeyboardShortcuts'
import type { ArticleSummary } from '../articles/api'
import type { useArticleActions } from '../articles/useArticleActions'

type ToggleActions = Pick<ReturnType<typeof useArticleActions>, 'toggleArchived' | 'toggleFavorite'>

/**
 * j/k move focus between the articles' title links; a/s archive or favorite the article that has focus. When the
 * focused article leaves the list (archived out of the inbox, say), focus moves to the one that took its place
 * instead of falling back to the top of the page. Returns the ref for the list element.
 */
export function useLibraryShortcuts(items: ArticleSummary[], actions: ToggleActions) {
  const list = useRef<HTMLUListElement>(null)
  const lastFocused = useRef<{ id: number; index: number } | null>(null)

  // ArticleCard marks each title link with data-article-link: what j and k move between, and Enter opens.
  const links = () =>
    Array.from(list.current?.querySelectorAll<HTMLElement>('[data-article-link]') ?? [])
  const focusedIndex = () =>
    links().findIndex((link) => link.closest('li')?.contains(document.activeElement) ?? false)

  const move = (step: 1 | -1) => {
    const all = links()
    const current = focusedIndex()
    const next = current === -1 ? 0 : Math.min(Math.max(current + step, 0), all.length - 1)
    all[next]?.focus()
  }
  const act = (action: (article: ArticleSummary) => void) => {
    const article = items[focusedIndex()]
    if (article) action(article)
  }

  useKeyboardShortcuts({
    j: () => move(1),
    k: () => move(-1),
    a: () => act(actions.toggleArchived),
    s: () => act(actions.toggleFavorite),
  })

  useEffect(() => {
    const last = lastFocused.current
    // Only when focus was lost with the article; a reader who moved on elsewhere keeps their place.
    if (!last || document.activeElement !== document.body) return
    if (items.some((article) => article.id === last.id)) return
    lastFocused.current = null
    const all = links()
    all[Math.min(last.index, all.length - 1)]?.focus()
  }, [items])

  const rememberFocus = useEffectEvent(() => {
    const index = focusedIndex()
    const article = items[index]
    if (article) lastFocused.current = { id: article.id, index }
  })
  useEffect(() => {
    const listener = () => rememberFocus()
    document.addEventListener('focusin', listener)
    return () => document.removeEventListener('focusin', listener)
  }, [])

  return list
}
