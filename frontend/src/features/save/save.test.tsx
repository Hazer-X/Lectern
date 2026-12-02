import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { describe, expect, test } from 'vitest'
import { fakeApi, json } from '../../test/fakeApi'
import { article, signedIn } from '../../test/fixtures'
import { renderApp } from '../../test/renderApp'
import type { ArticleSummary } from '../articles/api'
import { bookmarkletCode } from './bookmarklet'
import { extractSharedUrl } from './extractSharedUrl'

/** A just-saved link: not fetched yet, so no title or site. */
const summary = (overrides: Partial<ArticleSummary>) =>
  article(7, {
    url: 'https://example.com/post',
    status: 'Pending',
    title: null,
    siteName: null,
    readingMinutes: null,
    ...overrides,
  })

describe('extractSharedUrl', () => {
  test.each([
    ['the url field', 'https://example.com/a', null, null, 'https://example.com/a'],
    [
      'a link inside the text',
      null,
      'Look at this https://example.com/b.',
      null,
      'https://example.com/b',
    ],
    ['a link inside the title', null, null, 'Post https://example.com/c', 'https://example.com/c'],
    [
      'the url field before the text',
      'https://example.com/a',
      'https://example.com/b',
      null,
      'https://example.com/a',
    ],
    [
      'the text when the url is not http(s)',
      'javascript:alert(1)',
      'https://example.com/b',
      null,
      'https://example.com/b',
    ],
    ['nothing usable', 'ftp://example.com', 'no link here', null, null],
    ['nothing at all', null, null, null, null],
  ])('finds %s', (_, url, text, title, expected) => {
    expect(extractSharedUrl(url, text, title)).toBe(expected)
  })
})

describe('bookmarklet', () => {
  test('sends the current page to this server and leaves the page itself alone', () => {
    const code = bookmarkletCode('https://lectern.example')
    const location = { href: 'https://news.example/story?id=1&x=y' }

    const result: unknown = new Function('location', 'document', code.slice('javascript:'.length))(
      location,
      { title: 'A story & more' },
    )

    expect(code.startsWith('javascript:')).toBe(true)
    expect(result).toBeUndefined()
    expect(location.href).toBe(
      'https://lectern.example/save?url=https%3A%2F%2Fnews.example%2Fstory%3Fid%3D1%26x%3Dy&title=A%20story%20%26%20more',
    )
  })
})

describe('save dialog', () => {
  test('Save link opens a dialog on any page, ready to type, and saves from there', async () => {
    const { calls } = fakeApi({
      ...signedIn,
      'POST /api/articles': () => json(202, summary({})),
      'GET /api/articles/7': () => json(200, summary({ status: 'Fetching' })),
    })
    renderApp('/archive')

    fireEvent.click(await screen.findByRole('button', { name: 'Save link' }))

    const dialog = screen.getByRole('dialog', { name: 'Save a link' })
    const field = within(dialog).getByLabelText('Link')
    expect(field).toHaveFocus()
    fireEvent.change(field, { target: { value: 'https://example.com/post' } })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }))

    expect(
      await within(dialog).findByText(/Fetching https:\/\/example.com\/post/),
    ).toBeInTheDocument()
    expect(calls.find((c) => c.method === 'POST')?.body).toEqual({
      url: 'https://example.com/post',
    })
  })

  test('closing and reopening starts with an empty form', async () => {
    fakeApi(signedIn)
    renderApp('/')
    const open = await screen.findByRole('button', { name: 'Save link' })

    fireEvent.click(open)
    fireEvent.change(screen.getByLabelText('Link'), { target: { value: 'https://example.com/a' } })
    fireEvent.click(screen.getByRole('button', { name: 'Close' }))
    fireEvent.click(open)

    expect(screen.getByLabelText('Link')).toHaveValue('')
  })
})

describe('save page', () => {
  test('shows the shared link but saves nothing until the user confirms', async () => {
    const states = [summary({ status: 'Fetching' }), summary({ status: 'Ready', title: 'A post' })]
    const { calls } = fakeApi({
      ...signedIn,
      'POST /api/articles': () => json(202, summary({})),
      'GET /api/articles/7': () => json(200, states.length > 1 ? states.shift() : states[0]),
    })
    renderApp('/save?url=https%3A%2F%2Fexample.com%2Fpost&title=A%20post')

    expect(await screen.findByLabelText('Link')).toHaveValue('https://example.com/post')
    expect(screen.getByText('A post')).toBeInTheDocument()
    expect(calls.some((c) => c.method === 'POST')).toBe(false)

    fireEvent.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByText(/Fetching https:\/\/example.com\/post/)).toBeInTheDocument()
    expect(
      await screen.findByText("Saved “A post”. It's ready to read.", {}, { timeout: 4000 }),
    ).toBeInTheDocument()
    const save = calls.find((c) => c.method === 'POST' && c.path === '/api/articles')
    expect(save?.body).toEqual({ url: 'https://example.com/post' })
    expect(save?.headers['X-XSRF-TOKEN']).toBe('test-antiforgery-token')
  })

  test('a scheduled retry is reported and not polled', async () => {
    const retrying = summary({ status: 'Pending', failureReason: 'The site did not answer.' })
    const { calls } = fakeApi({
      ...signedIn,
      'POST /api/articles': () => json(202, retrying),
      'GET /api/articles/7': () => json(200, retrying),
    })
    renderApp('/save?url=https%3A%2F%2Fexample.com%2Fpost')

    fireEvent.click(await screen.findByRole('button', { name: 'Save' }))

    expect(
      await screen.findByText(
        'Saved. Lectern could not fetch it yet (The site did not answer.) and will try again later.',
      ),
    ).toBeInTheDocument()
    // Longer than the poll interval; only the refetch on mount (stale in tests) may happen.
    await new Promise((resolve) => setTimeout(resolve, 2000))
    expect(calls.filter((c) => c.path === '/api/articles/7').length).toBeLessThanOrEqual(1)
  })

  test('a rejected link shows the server message', async () => {
    fakeApi({
      ...signedIn,
      'POST /api/articles': () =>
        json(400, {
          title: 'One or more validation errors occurred.',
          errors: { url: ['Enter a full link starting with http:// or https://.'] },
        }),
    })
    renderApp('/save')

    fireEvent.change(await screen.findByLabelText('Link'), { target: { value: 'not a link' } })
    fireEvent.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Enter a full link starting with http:// or https://.',
    )
  })

  test('a signed-out visitor signs in first and comes back to the same link', async () => {
    fakeApi()
    const { router } = renderApp('/save?url=https%3A%2F%2Fexample.com%2Fpost')

    await screen.findByRole('heading', { name: 'Sign in' })

    const returnTo = new URLSearchParams(router.state.location.search).get('returnTo')
    expect(returnTo).toBe('/save?url=https%3A%2F%2Fexample.com%2Fpost')
  })

  test('offers the bookmarklet for this server', async () => {
    fakeApi(signedIn)
    renderApp('/save')

    const link = await screen.findByRole('link', { name: 'Save to Lectern' })

    await waitFor(() =>
      expect(link).toHaveAttribute('href', bookmarkletCode(window.location.origin)),
    )
  })
})
