import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, test, vi } from 'vitest'
import { fakeApi, json, type RecordedCall } from '../../test/fakeApi'
import { article, signedIn } from '../../test/fixtures'
import { renderApp } from '../../test/renderApp'
import type { ArticleContent, ArticleSummary } from '../articles/api'

function content(overrides: Partial<ArticleContent> = {}): ArticleContent {
  return {
    html: '<p>The first paragraph.</p><h1>A section</h1>',
    byline: 'Ada Lovelace',
    publishedAt: '2026-10-03T08:30:00Z',
    wordCount: 900,
    language: 'en',
    canonicalUrl: 'https://example.com/canonical',
    ...overrides,
  }
}

/**
 * One article whose summary the test can change, e.g. to finish a fetch while the page polls. PATCH changes the
 * fields that are not null, like the Api.
 */
function readerServer(initial: ArticleSummary) {
  let current = initial
  return {
    set: (next: ArticleSummary) => (current = next),
    handlers: {
      ...signedIn,
      [`GET /api/articles/${initial.id}`]: () => json(200, current),
      [`PATCH /api/articles/${initial.id}`]: (call: RecordedCall) => {
        const sent = Object.entries(call.body as object).filter(([, value]) => value !== null)
        current = { ...current, ...Object.fromEntries(sent) }
        return json(200, current)
      },
      [`GET /api/articles/${initial.id}/content`]: () =>
        current.status === 'Ready' ? json(200, content()) : json(404, { title: 'Not Found' }),
    },
  }
}

afterEach(() => vi.restoreAllMocks())

describe('reader', () => {
  test('the library opens articles in the reader', async () => {
    fakeApi({
      ...signedIn,
      'GET /api/articles': () => json(200, { items: [article(1)], nextCursor: null }),
    })
    renderApp('/')

    expect(await screen.findByRole('link', { name: 'Post 1' })).toHaveAttribute(
      'href',
      '/articles/1',
    )
  })

  test('shows the article with its details and a link to the original', async () => {
    fakeApi(readerServer(article(1, { siteName: 'Example', readingMinutes: 4 })).handlers)
    renderApp('/articles/1')

    const title = await screen.findByRole('heading', { level: 1, name: 'Post 1' })
    expect(await screen.findByText('The first paragraph.')).toBeInTheDocument()
    // The article's own top-level heading sits below the page title.
    expect(screen.getByRole('heading', { level: 2, name: 'A section' })).toBeInTheDocument()
    const details = screen.getByText('Ada Lovelace').closest('p')!
    expect(details).toHaveTextContent(/^Example · Ada Lovelace · .+ · 4 min read$/)
    expect(details.querySelector('time')).toHaveAttribute('datetime', '2026-10-03T08:30:00Z')
    expect(title).toHaveAttribute('lang', 'en')
    const original = screen.getByRole('link', { name: 'Open the original (opens in a new tab)' })
    expect(original).toHaveAttribute('href', 'https://example.com/canonical')
    expect(original).toHaveAttribute('rel', 'noopener noreferrer')
    expect(document.title).toBe('Post 1 · Lectern')
  })

  test('says the article is being fetched, then shows it once it is ready', async () => {
    const server = readerServer(article(1, { status: 'Fetching' }))
    const { calls } = fakeApi(server.handlers)
    renderApp('/articles/1')

    expect(await screen.findByText(/^Fetching this article\./)).toHaveRole('status')
    expect(calls.some((c) => c.path.endsWith('/content'))).toBe(false)
    server.set(article(1))

    expect(
      await screen.findByText('The first paragraph.', {}, { timeout: 3000 }),
    ).toBeInTheDocument()
  })

  test('explains a failed fetch and still links to the original', async () => {
    fakeApi(
      readerServer(article(1, { status: 'Failed', failureReason: 'The site did not answer.' }))
        .handlers,
    )
    renderApp('/articles/1')

    expect(
      await screen.findByText(
        'Could not fetch this article. The site did not answer. You can still read it on the original site.',
      ),
    ).toHaveRole('status')
    expect(
      screen.getByRole('link', { name: 'Open the original (opens in a new tab)' }),
    ).toHaveAttribute('href', 'https://example.com/1')
  })

  test('an article the server does not know is not found', async () => {
    fakeApi(signedIn)
    renderApp('/articles/99')

    expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeInTheDocument()
  })

  test.each(['/articles/abc', '/articles/0', '/articles/01', '/articles/1.5'])(
    '%s is not an article address, so the server is not asked',
    async (path) => {
      const { calls } = fakeApi(signedIn)
      renderApp(path)

      expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeInTheDocument()
      expect(calls.some((c) => c.path.startsWith('/api/articles'))).toBe(false)
    },
  )

  test('archives and favorites from the reader', async () => {
    const { calls } = fakeApi(readerServer(article(1)).handlers)
    renderApp('/articles/1')

    fireEvent.click(await screen.findByRole('button', { name: 'Archive “Post 1”' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Favorite “Post 1”' }))

    expect(
      await screen.findByRole('button', { name: 'Move to inbox “Post 1”' }),
    ).toBeInTheDocument()
    await waitFor(() =>
      expect(screen.getByRole('button', { name: 'Favorite “Post 1”' })).toHaveAttribute(
        'aria-pressed',
        'true',
      ),
    )
    expect(calls.filter((c) => c.method === 'PATCH').map((c) => c.body)).toEqual([
      { isArchived: true, isFavorite: null, progressPercent: null },
      { isArchived: null, isFavorite: true, progressPercent: null },
    ])
  })

  test('deleting asks first, then goes back to the inbox', async () => {
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(true)
    const { calls } = fakeApi({
      ...readerServer(article(1)).handlers,
      'DELETE /api/articles/1': () => new Response(null, { status: 204 }),
    })
    const { router } = renderApp('/articles/1')

    fireEvent.click(await screen.findByRole('button', { name: 'Delete “Post 1”' }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/'))
    expect(confirm).toHaveBeenCalledWith("Delete “Post 1”? This can't be undone.")
    expect(calls.some((c) => c.method === 'DELETE')).toBe(true)
  })

  test('back returns to the page the reader came from', async () => {
    fakeApi({
      ...readerServer(article(1)).handlers,
      'GET /api/articles': () => json(200, { items: [article(1)], nextCursor: null }),
    })
    const { router } = renderApp('/archive')
    fireEvent.click(await screen.findByRole('link', { name: 'Post 1' }))

    const back = await screen.findByRole('link', { name: '← Back' })
    fireEvent.click(back)

    await waitFor(() => expect(router.state.location.pathname).toBe('/archive'))
  })

  test('back goes to the inbox when the article was opened directly', async () => {
    fakeApi(readerServer(article(1)).handlers)
    const { router } = renderApp('/articles/1')

    const main = await screen.findByRole('main')
    fireEvent.click(await within(main).findByRole('link', { name: '← Back' }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/'))
  })
})
