import { useMutation, useQuery, useQueryClient, type QueryClient } from '@tanstack/react-query'
import { api } from '../../api/client'
import type { Schemas } from '../../api/types'
import type { Anchor } from './textOffsets'

export type Highlight = Schemas['HighlightResponse']
export type HighlightColor = Schemas['HighlightColor']

/** In the order the toolbar and the edit dialog offer them, with whole class names so Tailwind generates them. */
export const highlightColors: {
  value: HighlightColor
  label: string
  swatch: string
  border: string
}[] = [
  { value: 'Yellow', label: 'Yellow', swatch: 'bg-hl-yellow', border: 'border-hl-yellow' },
  { value: 'Green', label: 'Green', swatch: 'bg-hl-green', border: 'border-hl-green' },
  { value: 'Blue', label: 'Blue', swatch: 'bg-hl-blue', border: 'border-hl-blue' },
  { value: 'Pink', label: 'Pink', swatch: 'bg-hl-pink', border: 'border-hl-pink' },
]

/** The server's limit (Highlight.MaxNoteLength). */
export const maxNoteLength = 10_000

export const highlightKeys = {
  article: (articleId: number) => ['highlights', articleId] as const,
}

/** The article's highlights in text order. Only asked for once the article has text. */
export function useHighlights(articleId: number, enabled: boolean) {
  return useQuery({
    queryKey: highlightKeys.article(articleId),
    queryFn: () => api<Highlight[]>(`/api/articles/${articleId}/highlights`),
    enabled,
  })
}

/** Not optimistic: the highlight shows once the server has stored it. */
export function useCreateHighlight(articleId: number) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ anchor, color }: { anchor: Anchor; color: HighlightColor }) =>
      api<Highlight>(`/api/articles/${articleId}/highlights`, {
        method: 'POST',
        body: { ...anchor, color, note: null } satisfies Schemas['CreateHighlightRequest'],
      }),
    onSuccess: (created) =>
      changeCached(queryClient, articleId, (highlights) =>
        [...highlights, created].sort((a, b) => a.startOffset - b.startOffset || a.id - b.id),
      ),
  })
}

/** Changes the colour and the note; an empty note removes it. */
export function useUpdateHighlight(articleId: number) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, color, note }: { id: number; color: HighlightColor; note: string }) =>
      api<Highlight>(`/api/highlights/${id}`, {
        method: 'PATCH',
        body: { color, note } satisfies Schemas['UpdateHighlightRequest'],
      }),
    onSuccess: (updated) =>
      changeCached(queryClient, articleId, (highlights) =>
        highlights.map((highlight) => (highlight.id === updated.id ? updated : highlight)),
      ),
  })
}

export function useDeleteHighlight(articleId: number) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: number) => api<void>(`/api/highlights/${id}`, { method: 'DELETE' }),
    onSuccess: (_result, id) =>
      changeCached(queryClient, articleId, (highlights) =>
        highlights.filter((highlight) => highlight.id !== id),
      ),
  })
}

function changeCached(
  queryClient: QueryClient,
  articleId: number,
  change: (highlights: Highlight[]) => Highlight[],
): void {
  queryClient.setQueryData<Highlight[]>(highlightKeys.article(articleId), (highlights) =>
    highlights ? change(highlights) : highlights,
  )
}
