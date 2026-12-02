import type { InfiniteData, QueryClient, QueryKey } from '@tanstack/react-query'
import type { Schemas } from '../../api/types'

type ArticleSummary = Schemas['ArticleSummary']
type ArticlePage = Schemas['ArticlePage']

export type ArticleView = 'inbox' | 'archive' | 'favorites'

/** What a list shows. Part of the query key, so each combination is cached on its own. */
export interface ArticleFilters {
  view: ArticleView
  q?: string
  tag?: number
}

export type ListData = InfiniteData<ArticlePage, string | null>

export const articleKeys = {
  all: ['articles'] as const,
  lists: ['articles', 'list'] as const,
  list: (filters: ArticleFilters) => ['articles', 'list', filters] as const,
  detail: (id: number) => ['articles', 'detail', id] as const,
  content: (id: number) => ['articles', 'content', id] as const,
}

/** Mirrors the server's view filters, so a changed article leaves lists it no longer belongs in. */
export function belongsIn(view: ArticleView, article: ArticleSummary): boolean {
  switch (view) {
    case 'inbox':
      return !article.isArchived
    case 'archive':
      return article.isArchived
    case 'favorites':
      return article.isFavorite
  }
}

/**
 * Applies `change` to one article everywhere it is cached: every loaded list page and its own entry. A null result
 * removes it. Returns a function that puts every cache entry back as it was, for when the server says no.
 */
export function changeCachedArticle(
  queryClient: QueryClient,
  id: number,
  change: (article: ArticleSummary) => ArticleSummary | null,
): () => void {
  const lists = queryClient.getQueriesData<ListData>({ queryKey: articleKeys.lists })
  const detailKey = articleKeys.detail(id)
  const detail = queryClient.getQueryData<ArticleSummary>(detailKey)

  for (const [key, data] of lists) {
    if (!data) continue
    const { view } = (key as ReturnType<typeof articleKeys.list>)[2]
    queryClient.setQueryData<ListData>(key, {
      ...data,
      pages: data.pages.map((page) => ({
        ...page,
        items: page.items.flatMap((article) => {
          if (article.id !== id) return [article]
          const changed = change(article)
          return changed && belongsIn(view, changed) ? [changed] : []
        }),
      })),
    })
  }
  if (detail) queryClient.setQueryData(detailKey, change(detail) ?? undefined)

  return () => {
    for (const [key, data] of lists) queryClient.setQueryData<ListData>(key as QueryKey, data)
    queryClient.setQueryData(detailKey, detail)
  }
}
