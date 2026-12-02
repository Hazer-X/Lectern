import { useCallback, useEffect, useRef, useState } from 'react'
import { errorMessage } from '../../api/client'
import { ErrorAlert } from '../../components/ErrorAlert'
import { secondaryButtonClass } from '../../components/styles'
import {
  useArticles,
  useDeleteArticle,
  useUpdateArticle,
  type ArticleChanges,
  type ArticleSummary,
} from '../articles/api'
import type { ArticleFilters } from '../articles/cache'
import { ArticleCard } from './ArticleCard'

export function ArticleList({ filters }: { filters: ArticleFilters }) {
  const articles = useArticles(filters)
  const update = useUpdateArticle()
  const remove = useDeleteArticle()
  // The last change the server refused. The list already shows the article as it was again.
  const [problem, setProblem] = useState<string | null>(null)

  const { hasNextPage, isFetchingNextPage, fetchNextPage } = articles
  const loadMore = useCallback(() => {
    if (hasNextPage && !isFetchingNextPage) void fetchNextPage()
  }, [hasNextPage, isFetchingNextPage, fetchNextPage])

  if (articles.isPending) return <output className="mt-6 block">Loading…</output>
  if (articles.isError) {
    return (
      <div className="mt-6">
        <ErrorAlert error={articles.error} />
      </div>
    )
  }

  const items = articles.data.pages.flatMap((page) => page.items)

  const change = (article: ArticleSummary, changes: ArticleChanges, action: string) => {
    setProblem(null)
    update.mutate(
      { id: article.id, changes },
      { onError: (error) => setProblem(refused(action, article, error)) },
    )
  }

  const confirmDelete = (article: ArticleSummary) => {
    if (!window.confirm(`Delete “${nameOf(article)}”? This can't be undone.`)) return
    setProblem(null)
    remove.mutate(article.id, { onError: (error) => setProblem(refused('delete', article, error)) })
  }

  return (
    <div className="mt-6">
      {problem && (
        <div className="mb-4">
          <ErrorAlert error={problem} />
        </div>
      )}
      {items.length === 0 ? (
        <p className="text-slate-700">{emptyMessage(filters)}</p>
      ) : (
        <ul aria-label="Articles" className="flex flex-col divide-y divide-slate-200">
          {items.map((article) => (
            <li key={article.id} className="py-4">
              <ArticleCard
                article={article}
                onArchive={() =>
                  change(
                    article,
                    { isArchived: !article.isArchived },
                    article.isArchived ? 'move to the inbox' : 'archive',
                  )
                }
                onFavorite={() =>
                  change(
                    article,
                    { isFavorite: !article.isFavorite },
                    article.isFavorite ? 'unfavorite' : 'favorite',
                  )
                }
                onDelete={() => confirmDelete(article)}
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

function nameOf(article: ArticleSummary): string {
  return article.title ?? article.url
}

function refused(action: string, article: ArticleSummary, error: unknown): string {
  return `Could not ${action} “${nameOf(article)}”. ${errorMessage(error)}`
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
