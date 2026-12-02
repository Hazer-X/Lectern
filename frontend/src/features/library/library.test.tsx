import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, test, vi } from 'vitest'
import { fakeApi, json, type RecordedCall } from '../../test/fakeApi'
import { renderApp } from '../../test/renderApp'
import type { ArticleSummary } from '../articles/api'

const signedIn = {
  'GET /api/auth/me': () => json(200, { id: '1', userName: 'alice', isAdmin: true }),
}

function article(id: number, overrides: Partial<ArticleSummary> = {}): ArticleSummary {
  return {
    id,
    url: `https://example.com/${id}`,
    status: 'Ready',
    failureReason: null,
    title: `Post ${id}`,
    siteName: 'Example',
    excerpt: null,
    leadImageUrl: null,
    readingMinutes: 4,
    savedAt: '2026-12-01T10:00:00Z',
    isArchived: false,
    isFavorite: false,
    tags: [],
    ...overrides,
  }
}

const searchOf = (call: RecordedCall) => new URL(call.path, 'http://lectern.test').searchParams

/**
 * Lists articles like the Api does, from state that PATCH and DELETE handlers can change. After freeze(), list
 * requests never answer, so whatever the screen shows comes from the client's cache, not from a refetch.
 */
function libraryServer(initial: ArticleSummary[]) {
  let articles = initial
  let frozen = false
  const inView = (view: string | null, a: ArticleSummary) =>
    view === 'archive' ? a.isArchived : view === 'favorites' ? a.isFavorite : !a.isArchived
  return {
    set: (next: ArticleSummary[]) => (articles = next),
    freeze: () => (frozen = true),
    handlers: {
      'GET /api/articles': (call: RecordedCall) =>
        frozen
          ? new Promise<Response>(() => {})
          : json(200, {
              items: articles.filter((a) => inView(searchOf(call).get('view'), a)),
              nextCursor: null,
            }),
    },
  }
}

/** A response the test releases by hand, to look at the screen while the request is in flight. */
function deferred(response: () => Response) {
  let release = () => {}
  const promise = new Promise<Response>((resolve) => (release = () => resolve(response())))
  return { handler: () => promise, release: () => release() }
}

const cardOf = (title: string) => screen.getByRole('heading', { name: title }).closest('article')!

afterEach(() => vi.restoreAllMocks())

describe('library lists', () => {
  test('the inbox lists articles and loads more pages on request', async () => {
    const { calls } = fakeApi({
      ...signedIn,
      'GET /api/articles': (call) =>
        searchOf(call).get('cursor') === 'page-2'
          ? json(200, { items: [article(1)], nextCursor: null })
          : json(200, { items: [article(3), article(2)], nextCursor: 'page-2' }),
    })
    renderApp('/')

    expect(await screen.findByRole('heading', { level: 1, name: 'Inbox' })).toBeInTheDocument()
    await screen.findByRole('heading', { name: 'Post 3' })
    expect(searchOf(calls.find((c) => c.path.startsWith('/api/articles'))!).get('view')).toBe(
      'inbox',
    )

    fireEvent.click(screen.getByRole('button', { name: 'Load more' }))

    expect(await screen.findByRole('heading', { name: 'Post 1' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Load more' })).not.toBeInTheDocument()
    expect(screen.getByText('3 articles shown')).toBeInTheDocument()
  })

  test.each([
    ['/archive', 'Archive', 'archive'],
    ['/favorites', 'Favorites', 'favorites'],
  ])('%s asks for its own list', async (path, heading, view) => {
    const { calls } = fakeApi(signedIn)
    renderApp(path)

    expect(await screen.findByRole('heading', { level: 1, name: heading })).toBeInTheDocument()
    await waitFor(() =>
      expect(calls.some((c) => c.path === `/api/articles?view=${view}`)).toBe(true),
    )
    expect(screen.getByRole('link', { name: heading })).toHaveAttribute('aria-current', 'page')
  })

  test('search and tag filter live in the URL and the request', async () => {
    const { calls } = fakeApi({
      ...signedIn,
      'GET /api/tags': () => json(200, [{ id: 3, name: 'rust', articleCount: 1 }]),
    })
    const { router } = renderApp('/')

    fireEvent.change(await screen.findByLabelText('Search'), { target: { value: '  borrow  ' } })
    fireEvent.click(screen.getByRole('button', { name: 'Search' }))
    await waitFor(() => expect(router.state.location.search).toBe('?q=borrow'))

    fireEvent.change(await screen.findByLabelText('Tag'), { target: { value: '3' } })
    await waitFor(() => expect(router.state.location.search).toBe('?q=borrow&tag=3'))
    await waitFor(() =>
      expect(calls.some((c) => c.path === '/api/articles?view=inbox&tag=3&q=borrow')).toBe(true),
    )
    expect(screen.getByText('No articles match.')).toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'Clear search' }))
    await waitFor(() => expect(router.state.location.search).toBe('?tag=3'))
  })

  test('cards show the fetch state and link their tags', async () => {
    fakeApi({
      ...signedIn,
      'GET /api/articles': () =>
        json(200, {
          items: [
            article(1, { status: 'Failed', failureReason: 'The site did not answer.' }),
            article(2, { tags: [{ id: 3, name: 'rust' }] }),
          ],
          nextCursor: null,
        }),
    })
    renderApp('/')

    expect(
      await screen.findByText(/Could not fetch: The site did not answer\./),
    ).toBeInTheDocument()
    expect(within(cardOf('Post 2')).getByRole('link', { name: 'rust' })).toHaveAttribute(
      'href',
      '/?tag=3',
    )
  })
})

describe('optimistic changes', () => {
  test('archiving removes the article from the inbox before the server answers', async () => {
    const server = libraryServer([article(1), article(2)])
    const patch = deferred(() => {
      server.set([article(1, { isArchived: true }), article(2)])
      return json(200, article(1, { isArchived: true }))
    })
    const { calls } = fakeApi({
      ...signedIn,
      ...server.handlers,
      'PATCH /api/articles/1': patch.handler,
    })
    renderApp('/')

    fireEvent.click(await screen.findByRole('button', { name: 'Archive “Post 1”' }))

    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Post 1' })).toBeNull())
    expect(calls.find((c) => c.method === 'PATCH')?.body).toEqual({
      isArchived: true,
      isFavorite: null,
    })
    patch.release()
    await waitFor(() => expect(screen.getByText('1 article shown')).toBeInTheDocument())
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  test('a refused archive puts the article back and says why', async () => {
    const server = libraryServer([article(1)])
    const patch = deferred(() => json(500, { title: 'Server error' }))
    fakeApi({ ...signedIn, ...server.handlers, 'PATCH /api/articles/1': patch.handler })
    renderApp('/')

    fireEvent.click(await screen.findByRole('button', { name: 'Archive “Post 1”' }))
    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Post 1' })).toBeNull())
    server.freeze()
    patch.release()

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Could not archive “Post 1”. Server error',
    )
    expect(await screen.findByRole('heading', { name: 'Post 1' })).toBeInTheDocument()
  })

  test('favoriting shows at once, and a refusal undoes it', async () => {
    const server = libraryServer([article(1)])
    const patch = deferred(() => json(500, { title: 'Server error' }))
    fakeApi({ ...signedIn, ...server.handlers, 'PATCH /api/articles/1': patch.handler })
    renderApp('/')

    const favorite = await screen.findByRole('button', { name: 'Favorite “Post 1”' })
    expect(favorite).toHaveAttribute('aria-pressed', 'false')
    fireEvent.click(favorite)

    await waitFor(() =>
      expect(screen.getByRole('button', { name: 'Favorite “Post 1”' })).toHaveAttribute(
        'aria-pressed',
        'true',
      ),
    )
    server.freeze()
    patch.release()
    await screen.findByRole('alert')
    await waitFor(() =>
      expect(screen.getByRole('button', { name: 'Favorite “Post 1”' })).toHaveAttribute(
        'aria-pressed',
        'false',
      ),
    )
  })

  test('delete asks first, removes at once, and puts the article back if refused', async () => {
    const server = libraryServer([article(1)])
    const remove = deferred(() => json(500, { title: 'Server error' }))
    const { calls } = fakeApi({
      ...signedIn,
      ...server.handlers,
      'DELETE /api/articles/1': remove.handler,
    })
    const confirm = vi.spyOn(window, 'confirm').mockReturnValueOnce(false).mockReturnValueOnce(true)
    renderApp('/')

    fireEvent.click(await screen.findByRole('button', { name: 'Delete “Post 1”' }))
    expect(calls.some((c) => c.method === 'DELETE')).toBe(false)

    fireEvent.click(screen.getByRole('button', { name: 'Delete “Post 1”' }))
    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Post 1' })).toBeNull())
    expect(confirm).toHaveBeenCalledWith("Delete “Post 1”? This can't be undone.")
    server.freeze()
    remove.release()

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not delete “Post 1”.')
    expect(await screen.findByRole('heading', { name: 'Post 1' })).toBeInTheDocument()
  })
})

describe('pages and errors', () => {
  test('an unknown address shows a not-found page', async () => {
    fakeApi(signedIn)
    renderApp('/no-such-page')

    expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Go to your inbox' })).toHaveAttribute('href', '/')
  })

  test('a page that crashes shows the error page instead of a blank screen', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => {})
    fakeApi({
      ...signedIn,
      'GET /api/articles': () => json(200, { items: [null], nextCursor: null }),
    })
    renderApp('/')

    expect(await screen.findByRole('heading', { name: 'Something went wrong' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Reload the page' })).toBeInTheDocument()
  })
})
