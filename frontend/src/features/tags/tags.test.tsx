import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, test, vi } from 'vitest'
import { fakeApi, json } from '../../test/fakeApi'
import { article, signedIn } from '../../test/fixtures'
import { renderApp } from '../../test/renderApp'
import type { TagSummary } from './api'

afterEach(() => vi.restoreAllMocks())

/** Tags the fake server knows; POST /api/tags adds to them. */
function tagServer(initial: TagSummary[]) {
  let tags = initial
  return {
    'GET /api/tags': () => json(200, tags),
    'POST /api/tags': () => {
      const created = { id: 9, name: 'go', articleCount: 0 }
      tags = [created, ...tags]
      return json(201, created)
    },
  }
}

const rust = { id: 3, name: 'rust', articleCount: 0 }

describe("editing an article's tags", () => {
  test('ticks an existing tag, creates a new one, and saves both', async () => {
    let saved = article(1)
    const { calls } = fakeApi({
      ...signedIn,
      ...tagServer([rust]),
      'GET /api/articles': () => json(200, { items: [saved], nextCursor: null }),
      'PUT /api/articles/1/tags': () => {
        saved = article(1, {
          tags: [
            { id: 9, name: 'go' },
            { id: 3, name: 'rust' },
          ],
        })
        return json(200, saved)
      },
    })
    renderApp('/')

    const toggle = await screen.findByRole('button', { name: 'Edit tags of “Post 1”' })
    fireEvent.click(toggle)
    expect(toggle).toHaveAttribute('aria-expanded', 'true')
    const editor = screen.getByRole('group', { name: 'Tags for “Post 1”' })

    fireEvent.click(await within(editor).findByRole('checkbox', { name: 'rust' }))
    fireEvent.change(screen.getByLabelText('New tag'), { target: { value: '  go  ' } })
    fireEvent.click(screen.getByRole('button', { name: 'Add tag' }))
    expect(await within(editor).findByRole('checkbox', { name: 'go' })).toBeChecked()
    expect(calls.find((c) => c.method === 'POST' && c.path === '/api/tags')?.body).toEqual({
      name: 'go',
    })

    fireEvent.click(screen.getByRole('button', { name: 'Save tags' }))

    await waitFor(() => expect(screen.queryByRole('group')).not.toBeInTheDocument())
    expect(calls.find((c) => c.method === 'PUT')?.body).toEqual({ tagIds: [3, 9] })
    const card = screen.getByRole('heading', { name: 'Post 1' }).closest('article')!
    expect(
      within(card)
        .getAllByRole('link', { name: /^(go|rust)$/ })
        .map((l) => l.textContent),
    ).toEqual(['go', 'rust'])
    expect(toggle).toHaveFocus()
  })

  test('a refused save keeps the editor open and says why', async () => {
    fakeApi({
      ...signedIn,
      ...tagServer([rust]),
      'GET /api/articles': () => json(200, { items: [article(1)], nextCursor: null }),
      'PUT /api/articles/1/tags': () =>
        json(400, {
          title: 'One or more validation errors occurred.',
          errors: { tagIds: ["One or more tags don't exist. Reload your tags and try again."] },
        }),
    })
    renderApp('/')

    fireEvent.click(await screen.findByRole('button', { name: 'Edit tags of “Post 1”' }))
    fireEvent.click(screen.getByRole('button', { name: 'Save tags' }))

    expect(await screen.findByRole('alert')).toHaveTextContent("One or more tags don't exist.")
    expect(screen.getByRole('group', { name: 'Tags for “Post 1”' })).toBeInTheDocument()
  })

  test('cancel closes the editor without saving', async () => {
    const { calls } = fakeApi({
      ...signedIn,
      ...tagServer([rust]),
      'GET /api/articles': () => json(200, { items: [article(1)], nextCursor: null }),
    })
    renderApp('/')

    const toggle = await screen.findByRole('button', { name: 'Edit tags of “Post 1”' })
    fireEvent.click(toggle)
    fireEvent.click(await screen.findByRole('checkbox', { name: 'rust' }))
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }))

    expect(screen.queryByRole('group')).not.toBeInTheDocument()
    expect(toggle).toHaveFocus()
    expect(calls.some((c) => c.method === 'PUT')).toBe(false)
  })
})

describe('tags page', () => {
  const tags = [
    { id: 3, name: 'rust', articleCount: 2 },
    { id: 4, name: 'go', articleCount: 1 },
  ]

  test('lists tags with their counts and links to their articles', async () => {
    fakeApi({ ...signedIn, 'GET /api/tags': () => json(200, tags) })
    renderApp('/tags')

    expect(await screen.findByRole('link', { name: 'rust' })).toHaveAttribute('href', '/?tag=3')
    expect(screen.getByText('2 articles')).toBeInTheDocument()
    expect(screen.getByText('1 article')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Tags' })).toHaveAttribute('aria-current', 'page')
  })

  test('renames a tag, and shows the server message when the name is taken', async () => {
    let attempts = 0
    const { calls } = fakeApi({
      ...signedIn,
      'GET /api/tags': () => json(200, tags),
      'PATCH /api/tags/3': () =>
        ++attempts === 1
          ? json(409, { title: 'You already have a tag with that name.' })
          : json(200, { id: 3, name: 'Rust', articleCount: 2 }),
    })
    renderApp('/tags')

    fireEvent.click(await screen.findByRole('button', { name: 'Rename “rust”' }))
    const field = screen.getByLabelText('New name for “rust”')
    fireEvent.change(field, { target: { value: 'go' } })
    fireEvent.click(screen.getByRole('button', { name: 'Save name' }))
    expect(await screen.findByRole('alert')).toHaveTextContent(
      'You already have a tag with that name.',
    )

    fireEvent.change(field, { target: { value: ' Rust ' } })
    fireEvent.click(screen.getByRole('button', { name: 'Save name' }))

    await waitFor(() => expect(screen.queryByLabelText('New name for “rust”')).toBeNull())
    expect(calls.filter((c) => c.method === 'PATCH').map((c) => c.body)).toEqual([
      { name: 'go' },
      { name: 'Rust' },
    ])
  })

  test('deletes a tag only after confirming', async () => {
    const { calls } = fakeApi({
      ...signedIn,
      'GET /api/tags': () => json(200, tags),
      'DELETE /api/tags/4': () => new Response(null, { status: 204 }),
    })
    const confirm = vi.spyOn(window, 'confirm').mockReturnValueOnce(false).mockReturnValueOnce(true)
    renderApp('/tags')

    const remove = await screen.findByRole('button', { name: 'Delete the tag “go”' })
    fireEvent.click(remove)
    expect(calls.some((c) => c.method === 'DELETE')).toBe(false)
    fireEvent.click(remove)

    await waitFor(() => expect(calls.some((c) => c.path === '/api/tags/4')).toBe(true))
    expect(confirm).toHaveBeenLastCalledWith(
      'Delete the tag “go”? It comes off 1 article; the articles stay.',
    )
  })
})
