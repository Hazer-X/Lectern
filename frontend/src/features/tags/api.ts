import { useQuery } from '@tanstack/react-query'
import { api } from '../../api/client'
import type { Schemas } from '../../api/types'

export type TagSummary = Schemas['TagSummary']

export const tagKeys = { all: ['tags'] as const }

/** The user's tags in name order, with how many articles each has. */
export function useTags() {
  return useQuery({ queryKey: tagKeys.all, queryFn: () => api<TagSummary[]>('/api/tags') })
}
