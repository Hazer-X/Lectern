import { useMutation, useQuery, useQueryClient, type QueryClient } from '@tanstack/react-query'
import { api } from '../../api/client'
import type { Schemas } from '../../api/types'

export type ApiToken = Schemas['TokenResponse']
export type CreatedToken = Schemas['CreatedTokenResponse']

export const tokenKeys = { all: ['tokens'] as const }

/** The server's limit (TokenEndpoints.MaxNameLength). */
export const maxTokenNameLength = 100

/** The user's tokens, newest first. Never includes the secret: the server only stores its hash. */
export function useTokens() {
  return useQuery({ queryKey: tokenKeys.all, queryFn: () => api<ApiToken[]>('/api/tokens') })
}

/** The answer is the only time the raw token is available. */
export function useCreateToken() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (name: string) =>
      api<CreatedToken>('/api/tokens', {
        method: 'POST',
        body: { name } satisfies Schemas['CreateTokenRequest'],
      }),
    onSuccess: () => refreshTokens(queryClient),
  })
}

/** Takes effect at once on the server: anything using the token stops saving. */
export function useRevokeToken() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: number) => api<void>(`/api/tokens/${id}`, { method: 'DELETE' }),
    onSuccess: () => refreshTokens(queryClient),
  })
}

/** Refreshes without waiting, so callers' own callbacks aren't held back by the refetch. */
function refreshTokens(queryClient: QueryClient): void {
  void queryClient.invalidateQueries({ queryKey: tokenKeys.all })
}
