import { useMutation, useQuery, useQueryClient, type QueryClient } from '@tanstack/react-query'
import { api } from '../../api/client'
import type { Schemas } from '../../api/types'
import { articleKeys } from '../articles/cache'

export type TagSummary = Schemas['TagSummary']

export const tagKeys = { all: ['tags'] as const }

/** The server's limit (Tag.MaxNameLength), so the browser stops typing where the server would refuse. */
export const maxTagNameLength = 64

/** The user's tags in name order, with how many articles each has. */
export function useTags() {
  return useQuery({ queryKey: tagKeys.all, queryFn: () => api<TagSummary[]>('/api/tags') })
}

/** Creating a name that exists returns that tag, so this doubles as "find or create". */
export function useCreateTag() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (name: string) =>
      api<TagSummary>('/api/tags', {
        method: 'POST',
        body: { name } satisfies Schemas['TagRequest'],
      }),
    onSuccess: () => refreshTags(queryClient),
  })
}

export function useRenameTag() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, name }: { id: number; name: string }) =>
      api<TagSummary>(`/api/tags/${id}`, {
        method: 'PATCH',
        body: { name } satisfies Schemas['TagRequest'],
      }),
    // Article cards show tag names too.
    onSuccess: () => refreshTagsAndArticles(queryClient),
  })
}

/** Also removes the tag from every article; the articles stay. */
export function useDeleteTag() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: number) => api<void>(`/api/tags/${id}`, { method: 'DELETE' }),
    onSuccess: () => refreshTagsAndArticles(queryClient),
  })
}

/** Refreshes without waiting, so callers' own callbacks aren't held back by the refetch. */
export function refreshTags(queryClient: QueryClient): void {
  void queryClient.invalidateQueries({ queryKey: tagKeys.all })
}

function refreshTagsAndArticles(queryClient: QueryClient): void {
  refreshTags(queryClient)
  void queryClient.invalidateQueries({ queryKey: articleKeys.all })
}
