import { screen, waitFor, within } from '@testing-library/react'
import { describe, expect, test } from 'vitest'
import { fakeApi, json, type RecordedCall } from '../../test/fakeApi'
import { article, signedIn } from '../../test/fixtures'
import { press } from '../../test/keyboard'
import { renderApp } from '../../test/renderApp'

const titleLink = (title: string) => screen.getByRole('link', { name: title })
const patches = (calls: RecordedCall[]) =>
  calls.filter((c) => c.method === 'PATCH').map((c) => [c.path, c.body])

/** An inbox of Post 1–3 that keeps archive and favorite changes to Post 2, like the Api. */
async function openInbox() {
  let articles = [article(1), article(2), article(3)]
  const api = fakeApi({
    ...signedIn,
    'GET /api/articles': () =>
      json(200, { items: articles.filter((a) => !a.isArchived), nextCursor: null }),
    'PATCH /api/articles/2': (call) => {
      const changes = Object.entries(call.body as object).filter(([, value]) => value !== null)
      articles = articles.map((a) => (a.id === 2 ? { ...a, ...Object.fromEntries(changes) } : a))
      return json(
        200,
        articles.find((a) => a.id === 2),
      )
    },
  })
  const app = renderApp('/')
  await screen.findByRole('link', { name: 'Post 3' })
  return { ...api, ...app }
}

describe('library shortcuts', () => {
  test('j and k move between the articles, without going past either end', async () => {
    await openInbox()

    press('j')
    expect(titleLink('Post 1')).toHaveFocus()
    press('j')
    press('j')
    press('j')
    expect(titleLink('Post 3')).toHaveFocus()
    press('k')
    expect(titleLink('Post 2')).toHaveFocus()
    press('k')
    press('k')
    expect(titleLink('Post 1')).toHaveFocus()
  })

  test('a archives the article with focus, and focus moves to the one that takes its place', async () => {
    const { calls } = await openInbox()
    press('j')
    press('j')

    press('a')

    await waitFor(() =>
      expect(screen.queryByRole('link', { name: 'Post 2' })).not.toBeInTheDocument(),
    )
    await waitFor(() => expect(titleLink('Post 3')).toHaveFocus())
    expect(patches(calls)).toEqual([
      ['/api/articles/2', { isArchived: true, isFavorite: null, progressPercent: null }],
    ])
  })

  test('s favorites the article that has focus, also from one of its buttons', async () => {
    const { calls } = await openInbox()
    const card = titleLink('Post 2').closest('article')!
    within(card).getByRole('button', { name: 'Favorite “Post 2”' }).focus()

    press('s')

    await waitFor(() =>
      expect(within(card).getByRole('button', { name: 'Favorite “Post 2”' })).toHaveAttribute(
        'aria-pressed',
        'true',
      ),
    )
    expect(patches(calls)).toEqual([
      ['/api/articles/2', { isArchived: null, isFavorite: true, progressPercent: null }],
    ])
  })

  test('a and s do nothing while no article has focus', async () => {
    const { calls } = await openInbox()

    press('a')
    press('s')

    expect(patches(calls)).toEqual([])
  })

  test('/ goes to the search box', async () => {
    await openInbox()

    const typed = press('/')

    expect(screen.getByRole('searchbox', { name: 'Search' })).toHaveFocus()
    // The key itself is not typed into the box.
    expect(typed).toBe(false)
  })
})
