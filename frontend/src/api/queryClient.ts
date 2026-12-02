import { QueryClient } from '@tanstack/react-query'
import { registerArticleMutations } from '../features/articles/api'
import { offlineCacheMaxAge } from '../pwa/offlineCache'

export function createQueryClient(): QueryClient {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: {
        staleTime: 30_000,
        // Must be at least maxAge so restored offline entries are not evicted on hydration.
        gcTime: offlineCacheMaxAge,
      },
    },
  })
  registerArticleMutations(queryClient)
  return queryClient
}
