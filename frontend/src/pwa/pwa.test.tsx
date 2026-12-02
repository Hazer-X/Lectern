import { onlineManager, QueryClient } from '@tanstack/react-query'
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { describe, expect, test, vi } from 'vitest'
import { saveProgress } from '../features/articles/api'
import { articleKeys } from '../features/articles/cache'
import { fakeApi } from '../test/fakeApi'
import { article, signedIn } from '../test/fixtures'
import { readerServer } from '../test/readerServer'
import { renderApp } from '../test/renderApp'
import { InstallButton } from './InstallButton'
import {
  clearOfflineData,
  runtimeCacheNames,
  shouldDehydrateMutation,
  shouldDehydrateQuery,
} from './offlineCache'
import type { BeforeInstallPromptEvent } from './useInstallPrompt'
import { syncInitialOnlineStatus } from './useOnlineStatus'

const alice = { id: '1', userName: 'alice', isAdmin: true }

describe('offline boot and banner', () => {
  test('opens the app from persisted /me when the server is unreachable', async () => {
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    queryClient.setQueryData(['auth', 'me'], alice)
    queryClient.setQueryData(articleKeys.list({ view: 'inbox' }), {
      pages: [{ items: [article(1, { title: 'Cached story' })], nextCursor: null }],
      pageParams: [null],
    })

    fakeApi({
      'GET /api/auth/me': () => Promise.reject(new TypeError('Failed to fetch')),
      'GET /api/articles': () => Promise.reject(new TypeError('Failed to fetch')),
    })

    renderApp('/', queryClient)

    expect(await screen.findByRole('link', { name: 'Cached story' })).toBeInTheDocument()
    expect(screen.queryByText(/Could not reach the server/)).not.toBeInTheDocument()
  })

  test('announces offline status and clears the banner when connectivity returns', async () => {
    fakeApi(signedIn)
    renderApp('/')
    await screen.findByRole('heading', { name: 'Inbox' })

    expect(screen.queryByText(/You are offline/)).not.toBeInTheDocument()

    act(() => onlineManager.setOnline(false))
    expect(screen.getByText(/You are offline/)).toBeInTheDocument()

    act(() => onlineManager.setOnline(true))
    expect(screen.queryByText(/You are offline/)).not.toBeInTheDocument()
  })

  test('syncInitialOnlineStatus marks onlineManager offline when booting without connectivity', () => {
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false)
    expect(onlineManager.isOnline()).toBe(true)

    syncInitialOnlineStatus()

    expect(onlineManager.isOnline()).toBe(false)
  })
})

describe('offline mutation queue', () => {
  test('queues archive and progress changes while offline and sends them on reconnect', async () => {
    const server = readerServer(article(1, { title: 'Offline Story', isArchived: false }))
    const { calls } = fakeApi(server.handlers)
    const { queryClient } = renderApp('/articles/1')
    await screen.findByText('The first paragraph.')

    act(() => onlineManager.setOnline(false))

    fireEvent.click(screen.getByRole('button', { name: 'Archive “Offline Story”' }))
    expect(
      await screen.findByRole('button', { name: 'Move to inbox “Offline Story”' }),
    ).toBeInTheDocument()

    void saveProgress(queryClient, 1, 75)

    expect(calls.filter((c) => c.method === 'PATCH')).toHaveLength(0)

    act(() => onlineManager.setOnline(true))
    await queryClient.resumePausedMutations()

    await waitFor(() => expect(calls.filter((c) => c.method === 'PATCH')).toHaveLength(2))
    const bodies = calls.filter((c) => c.method === 'PATCH').map((c) => c.body)
    expect(bodies).toContainEqual({ isArchived: true, isFavorite: null, progressPercent: null })
    expect(bodies).toContainEqual({ isArchived: null, isFavorite: null, progressPercent: 75 })
  })
})

describe('offline persistence filter and cleanup', () => {
  test('persists only allowlisted successful queries and paused mutations', () => {
    const queryClient = new QueryClient()
    queryClient.setQueryData(['auth', 'me'], alice)
    queryClient.setQueryData(['auth', 'options'], { registrationOpen: false, oidc: null })
    queryClient.setQueryData(['articles', 'detail', 1], article(1))
    queryClient.setQueryData(['tags'], [])
    queryClient.setQueryData(['settings'], { theme: 'System' })
    queryClient.setQueryData(['highlights', 1], [])
    queryClient.setQueryData(['tokens'], [{ id: 1 }])
    queryClient.setQueryData(['imports'], [])

    const check = (key: readonly unknown[]) => {
      const query = queryClient.getQueryCache().find({ queryKey: key })
      if (!query) throw new Error(`Missing query for ${JSON.stringify(key)}`)
      return shouldDehydrateQuery(query)
    }

    expect(check(['auth', 'me'])).toBe(true)
    expect(check(['articles', 'detail', 1])).toBe(true)
    expect(check(['tags'])).toBe(true)
    expect(check(['settings'])).toBe(true)
    expect(check(['highlights', 1])).toBe(true)
    expect(check(['auth', 'options'])).toBe(false)
    expect(check(['tokens'])).toBe(false)
    expect(check(['imports'])).toBe(false)

    // Signed-out /me is not persisted.
    queryClient.setQueryData(['auth', 'me'], null)
    expect(check(['auth', 'me'])).toBe(false)

    const paused = queryClient
      .getMutationCache()
      .build<unknown, Error, unknown, unknown>(queryClient, { mutationKey: ['test'] })
    paused.state.isPaused = true
    const active = queryClient
      .getMutationCache()
      .build<unknown, Error, unknown, unknown>(queryClient, { mutationKey: ['test'] })
    active.state.isPaused = false

    expect(shouldDehydrateMutation(paused)).toBe(true)
    expect(shouldDehydrateMutation(active)).toBe(false)
  })

  test('clearOfflineData removes the service-worker runtime caches', async () => {
    const deleteCache = vi.fn().mockResolvedValue(true)
    vi.stubGlobal('caches', { delete: deleteCache })

    await clearOfflineData()

    for (const name of runtimeCacheNames) {
      expect(deleteCache).toHaveBeenCalledWith(name)
    }
  })

  test('signing out clears the offline runtime caches', async () => {
    const deleteCache = vi.fn().mockResolvedValue(true)
    vi.stubGlobal('caches', { delete: deleteCache })
    fakeApi({
      ...signedIn,
      'POST /api/auth/logout': () => new Response(null, { status: 204 }),
    })
    renderApp('/')

    fireEvent.click(await screen.findByRole('button', { name: 'Sign out' }))

    await waitFor(() => {
      for (const name of runtimeCacheNames) {
        expect(deleteCache).toHaveBeenCalledWith(name)
      }
    })
  })
})

describe('InstallButton', () => {
  test('stays hidden until beforeinstallprompt fires, prompts on click, and hides after', async () => {
    render(<InstallButton />)
    expect(screen.queryByRole('button', { name: 'Install app' })).not.toBeInTheDocument()

    const prompt = vi.fn().mockResolvedValue(undefined)
    const event = Object.assign(new Event('beforeinstallprompt', { cancelable: true }), {
      prompt,
      userChoice: Promise.resolve({ outcome: 'accepted' as const }),
    }) as BeforeInstallPromptEvent

    act(() => {
      window.dispatchEvent(event)
    })

    expect(event.defaultPrevented).toBe(true)
    const button = screen.getByRole('button', { name: 'Install app' })
    fireEvent.click(button)

    await waitFor(() => expect(prompt).toHaveBeenCalledOnce())
    expect(screen.queryByRole('button', { name: 'Install app' })).not.toBeInTheDocument()
  })

  test('hides when appinstalled fires', () => {
    render(<InstallButton />)
    const event = Object.assign(new Event('beforeinstallprompt', { cancelable: true }), {
      prompt: vi.fn().mockResolvedValue(undefined),
      userChoice: Promise.resolve({ outcome: 'dismissed' as const }),
    }) as BeforeInstallPromptEvent

    act(() => {
      window.dispatchEvent(event)
    })
    expect(screen.getByRole('button', { name: 'Install app' })).toBeInTheDocument()

    act(() => {
      window.dispatchEvent(new Event('appinstalled'))
    })
    expect(screen.queryByRole('button', { name: 'Install app' })).not.toBeInTheDocument()
  })
})
