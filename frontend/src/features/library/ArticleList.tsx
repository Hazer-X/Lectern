import { useCallback, useEffect, useMemo, useRef } from 'react'
import { ErrorAlert } from '../../components/ErrorAlert'
import { secondaryButtonClass } from '../../components/styles'
import { useArticles } from '../articles/api'
import type { ArticleFilters } from '../articles/cache'
import { useArticleActions } from '../articles/useArticleActions'
import { ArticleCard } from './ArticleCard'
import { useLibraryShortcuts } from './useLibraryShortcuts'

export function ArticleList({ filters }: { filters: ArticleFilters }) {
  const articles = useArticles(filters)
  const actions = useArticleActions()
  const items = useMemo(
    () => articles.data?.pages.flatMap((page) => page.items) ?? [],
    [articles.data],
  )
  const list = useLibraryShortcuts(items, actions)

  const { hasNextPage, isFetchingNextPage, fetchNextPage } = articles
  const loadMore = useCallback(() => {
    if (hasNextPage && !isFetchingNextPage) void fetchNextPage()
  }, [hasNextPage, isFetchingNextPage, fetchNextPage])

  if (articles.isPending) return <output className="mt-6 block">Loading…</output>
  if (articles.isError && !articles.data) {
    return (
      <div className="mt-6">
        <ErrorAlert error={articles.error} />
      </div>
    )
  }

  return (
    <div className="mt-6">
      {actions.problem && (
        <div className="mb-4">
          <ErrorAlert error={actions.problem} />
        </div>
      )}
      {items.length === 0 ? (
        <p className="text-muted">{emptyMessage(filters)}</p>
      ) : (
        <ul ref={list} aria-label="Articles" className="flex flex-col divide-y divide-line">
          {items.map((article) => (
            <li key={article.id} className="py-4">
              <ArticleCard
                article={article}
                onArchive={() => actions.toggleArchived(article)}
                onFavorite={() => actions.toggleFavorite(article)}
                onDelete={() => actions.confirmDelete(article)}
              />
            </li>
          ))}
        </ul>
      )}
      <output className="sr-only">
        {items.length} {items.length === 1 ? 'article' : 'articles'} shown
      </output>
      {hasNextPage && <LoadMore onLoad={loadMore} loading={isFetchingNextPage} />}
    </div>
  )
}

/** A button for keyboards and screen readers that also loads by itself when scrolled into view. */
function LoadMore({ onLoad, loading }: { onLoad: () => void; loading: boolean }) {
  const button = useRef<HTMLButtonElement>(null)
  useEffect(() => {
    const target = button.current
    if (!target || typeof IntersectionObserver === 'undefined') return
    const observer = new IntersectionObserver(
      (entries) => {
        if (entries.some((entry) => entry.isIntersecting)) onLoad()
      },
      { rootMargin: '400px' },
    )
    observer.observe(target)
    return () => observer.disconnect()
  }, [onLoad])

  return (
    <button
      ref={button}
      type="button"
      onClick={onLoad}
      disabled={loading}
      className={`mt-4 ${secondaryButtonClass}`}
    >
      {loading ? 'Loading…' : 'Load more'}
    </button>
  )
}

function emptyMessage({ view, q, tag }: ArticleFilters): string {
  if (q || tag !== undefined) return 'No articles match.'
  switch (view) {
    case 'inbox':
      return 'Your inbox is empty. Save a link to get started.'
    case 'archive':
      return 'Nothing archived yet.'
    case 'favorites':
      return 'No favorites yet.'
  }
}
