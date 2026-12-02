import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../../api/client'
import type { Schemas } from '../../api/types'

/** An article without its body. `failureReason` is also set while a retry is scheduled. */
export type ArticleSummary = Schemas['ArticleSummary']

const pollInterval = 1500

const articleKey = (id: number) => ['articles', id] as const

/** True while a fetch is about to happen or running; false once ready, failed or waiting for a later retry. */
export function isBeingFetched(article: ArticleSummary): boolean {
  return (
    article.status === 'Fetching' ||
    (article.status === 'Pending' && article.failureReason === null)
  )
}

export function useSaveArticle() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (url: string) =>
      api<ArticleSummary>('/api/articles', {
        method: 'POST',
        body: { url } satisfies Schemas['SaveArticleRequest'],
      }),
    onSuccess: (article) => queryClient.setQueryData(articleKey(article.id), article),
  })
}

/** One article's summary, refreshed while it is being fetched so its status stays live. */
export function useArticle(id: number) {
  return useQuery({
    queryKey: articleKey(id),
    queryFn: () => api<ArticleSummary>(`/api/articles/${id}`),
    refetchInterval: (query) =>
      query.state.data && isBeingFetched(query.state.data) ? pollInterval : false,
  })
}
