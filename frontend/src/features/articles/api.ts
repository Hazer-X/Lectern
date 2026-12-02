import {
  useInfiniteQuery,
  useMutation,
  useQuery,
  useQueryClient,
  type QueryClient,
} from '@tanstack/react-query'
import { api } from '../../api/client'
import type { Schemas } from '../../api/types'
import { refreshTags } from '../tags/api'
import { articleKeys, changeCachedArticle, type ArticleFilters } from './cache'

/** An article without its body. `failureReason` is also set while a retry is scheduled. */
export type ArticleSummary = Schemas['ArticleSummary']
export type ArticlePage = Schemas['ArticlePage']
/** The sanitized body and the details only the reader shows. */
export type ArticleContent = Schemas['ArticleContentResponse']

/** The fields a reader changes from a list; anything left out stays as it is. */
export type ArticleChanges = Partial<Record<'isArchived' | 'isFavorite', boolean>>

export interface UpdateArticleVariables {
  id: number
  changes: ArticleChanges
}

export interface ProgressVariables {
  id: number
  progressPercent: number
}

export const articleMutationKeys = {
  update: ['articles', 'update'] as const,
  progress: ['articles', 'progress'] as const,
}

const detailPollInterval = 1500
const listPollInterval = 3000

function patchArticle({ id, changes }: UpdateArticleVariables): Promise<ArticleSummary> {
  return api<ArticleSummary>(`/api/articles/${id}`, {
    method: 'PATCH',
    body: {
      isArchived: changes.isArchived ?? null,
      isFavorite: changes.isFavorite ?? null,
      progressPercent: null,
    } satisfies Schemas['UpdateArticleRequest'],
  })
}

function patchProgress({ id, progressPercent }: ProgressVariables): Promise<ArticleSummary> {
  return api<ArticleSummary>(`/api/articles/${id}`, {
    method: 'PATCH',
    body: {
      isArchived: null,
      isFavorite: null,
      progressPercent,
    } satisfies Schemas['UpdateArticleRequest'],
    keepalive: true,
  })
}

function applySavedProgress(queryClient: QueryClient, saved: ArticleSummary): void {
  // Only the progress: an archive or favorite change made meanwhile has its own request and rollback.
  changeCachedArticle(queryClient, saved.id, (article) => ({
    ...article,
    progressPercent: saved.progressPercent,
  }))
}

/**
 * Registers handlers for offline-capable mutations so paused mutations restored from IndexedDB after a reload
 * know how to send themselves once the browser is back online.
 */
export function registerArticleMutations(queryClient: QueryClient): void {
  queryClient.setMutationDefaults(articleMutationKeys.update, {
    mutationFn: patchArticle,
    onSettled: (_data, _error, variables: UpdateArticleVariables) =>
      refreshArticle(queryClient, variables.id),
  })
  queryClient.setMutationDefaults(articleMutationKeys.progress, {
    mutationFn: patchProgress,
    onSuccess: (saved: ArticleSummary) => applySavedProgress(queryClient, saved),
  })
}

/** True while a fetch is about to happen or running; false once ready, failed or waiting for a later retry. */
export function isBeingFetched(article: ArticleSummary): boolean {
  return (
    article.status === 'Fetching' ||
    (article.status === 'Pending' && article.failureReason === null)
  )
}

/** The title, or the link while there is none yet. */
export function articleName(article: ArticleSummary): string {
  return article.title ?? article.url
}

export function listUrl(filters: ArticleFilters, cursor: string | null): string {
  const params = new URLSearchParams({ view: filters.view })
  if (filters.tag !== undefined) params.set('tag', String(filters.tag))
  if (filters.q) params.set('q', filters.q)
  if (cursor) params.set('cursor', cursor)
  return `/api/articles?${params}`
}

/** Pages of a list, newest first. Refreshes while any loaded article is still being fetched. */
export function useArticles(filters: ArticleFilters) {
  return useInfiniteQuery({
    queryKey: articleKeys.list(filters),
    queryFn: ({ pageParam }) => api<ArticlePage>(listUrl(filters, pageParam)),
    initialPageParam: null as string | null,
    getNextPageParam: (lastPage) => lastPage.nextCursor,
    refetchInterval: (query) =>
      query.state.data?.pages.some((page) => page.items.some(isBeingFetched))
        ? listPollInterval
        : false,
  })
}

export function useSaveArticle() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (url: string) =>
      api<ArticleSummary>('/api/articles', {
        method: 'POST',
        body: { url } satisfies Schemas['SaveArticleRequest'],
      }),
    onSuccess: async (article) => {
      queryClient.setQueryData(articleKeys.detail(article.id), article)
      await queryClient.invalidateQueries({ queryKey: articleKeys.lists })
    },
  })
}

/** One article's summary, refreshed while it is being fetched so its status stays live. */
export function useArticle(id: number) {
  return useQuery({
    queryKey: articleKeys.detail(id),
    queryFn: () => api<ArticleSummary>(`/api/articles/${id}`),
    // Refresh from the server on open/reload when online so progress and flags synced on another device stay current.
    refetchOnMount: 'always',
    refetchInterval: (query) =>
      query.state.data && isBeingFetched(query.state.data) ? detailPollInterval : false,
  })
}

/** The article's body, once it is fetched (the server answers 404 before that). */
export function useArticleContent(id: number, enabled: boolean) {
  return useQuery({
    queryKey: articleKeys.content(id),
    queryFn: () => api<ArticleContent>(`/api/articles/${id}/content`),
    enabled,
  })
}

/**
 * Archive/favorite changes show at once (optimistic), queue while offline, and roll back if the server refuses;
 * the lists are refreshed afterwards either way.
 */
export function useUpdateArticle() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationKey: articleMutationKeys.update,
    mutationFn: patchArticle,
    onMutate: async ({ id, changes }: UpdateArticleVariables) => {
      await queryClient.cancelQueries({ queryKey: articleKeys.all })
      return { restore: changeCachedArticle(queryClient, id, (a) => ({ ...a, ...changes })) }
    },
    onError: (_error, _variables, onMutateResult) => onMutateResult?.restore(),
    onSettled: (_data, _error, variables) => refreshArticle(queryClient, variables.id),
  })
}

/**
 * Saves how far the article has been read. Runs directly on the mutation cache so it can finish after the reader
 * unmounts (keepalive) and pause/resume automatically when offline.
 */
export async function saveProgress(
  queryClient: QueryClient,
  id: number,
  progressPercent: number,
): Promise<void> {
  const restore = changeCachedArticle(queryClient, id, (article) => ({
    ...article,
    progressPercent,
  }))

  const mutation = queryClient
    .getMutationCache()
    .build<ArticleSummary, Error, ProgressVariables, unknown>(queryClient, {
      mutationKey: articleMutationKeys.progress,
    })

  try {
    await mutation.execute({ id, progressPercent })
  } catch (error) {
    restore()
    throw error
  }
}

/** Removes the article from every list at once; puts it back if the server refuses. */
export function useDeleteArticle() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: number) => api<void>(`/api/articles/${id}`, { method: 'DELETE' }),
    onMutate: async (id) => {
      await queryClient.cancelQueries({ queryKey: articleKeys.all })
      return { restore: changeCachedArticle(queryClient, id, () => null) }
    },
    onError: (_error, _id, onMutateResult) => onMutateResult?.restore(),
    onSettled: () => refreshLists(queryClient),
  })
}

/** Replaces the article's tags with `tagIds`. Not optimistic: the editor waits for the server's answer. */
export function useSetArticleTags() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, tagIds }: { id: number; tagIds: number[] }) =>
      api<ArticleSummary>(`/api/articles/${id}/tags`, {
        method: 'PUT',
        body: { tagIds } satisfies Schemas['SetArticleTagsRequest'],
      }),
    onSuccess: (article) => {
      changeCachedArticle(queryClient, article.id, () => article)
      // Tag filters and tag counts may have changed.
      refreshLists(queryClient)
      refreshTags(queryClient)
    },
  })
}

/**
 * Refetches the lists without waiting: a returned promise would hold back the caller's onError (and its message)
 * until the refetch finished, which on a slow connection is a long, silent wait.
 */
function refreshLists(queryClient: QueryClient): void {
  void queryClient.invalidateQueries({ queryKey: articleKeys.lists })
}

function refreshArticle(queryClient: QueryClient, id: number): void {
  refreshLists(queryClient)
  void queryClient.invalidateQueries({ queryKey: articleKeys.detail(id) })
}
