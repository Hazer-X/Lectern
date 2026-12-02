import { createAsyncStoragePersister } from '@tanstack/query-async-storage-persister'
import type { Mutation, Query } from '@tanstack/react-query'
import { del, get, set } from 'idb-keyval'

const queryCacheKey = 'lectern.query-cache'

/** Keep persisted offline data and cached queries for 7 days. */
export const offlineCacheMaxAge = 7 * 24 * 60 * 60 * 1000

/** Runtime caches populated by the service worker that belong to the signed-in user. */
export const runtimeCacheNames = ['lectern-article-content', 'lectern-images'] as const

const persistedTopLevelKeys = new Set(['articles', 'tags', 'settings', 'highlights'])

const idbStorage = {
  getItem: (key: string) => get<string>(key).then((value) => value ?? null),
  setItem: (key: string, value: string) => set(key, value),
  removeItem: (key: string) => del(key),
}

export function createQueryPersister() {
  return createAsyncStoragePersister({
    storage: idbStorage,
    key: queryCacheKey,
    throttleTime: 100,
  })
}

/**
 * Persists only the data needed to boot and read offline: the signed-in user (/me), articles, tags, settings and
 * highlights. Signed-out /me responses, auth options, tokens and import jobs are never stored.
 */
export function shouldDehydrateQuery(query: Query): boolean {
  if (query.state.status !== 'success') return false
  const [root, second] = query.queryKey
  if (root === 'auth' && second === 'me') return Boolean(query.state.data)
  return typeof root === 'string' && persistedTopLevelKeys.has(root)
}

/** Only mutations waiting for connectivity are persisted so they can sync after a reload. */
export function shouldDehydrateMutation(mutation: Mutation): boolean {
  return mutation.state.isPaused
}

/**
 * Drops all user-scoped offline storage (persisted TanStack Query cache and service-worker runtime caches).
 * Called on sign-out and before a new sign-in so one account's cached articles never leak to another on a shared device.
 */
export async function clearOfflineData(): Promise<void> {
  await Promise.all([
    (async () => {
      if (typeof indexedDB === 'undefined') return
      try {
        await del(queryCacheKey)
      } catch {
        // IndexedDB can be unavailable in private browsing or restricted contexts.
      }
    })(),
    typeof caches !== 'undefined'
      ? Promise.all(runtimeCacheNames.map((name) => caches.delete(name))).catch(() => {})
      : Promise.resolve(),
  ])
}
