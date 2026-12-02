import { fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, test, vi } from 'vitest'
import { fakeApi, json, type RecordedCall } from '../../test/fakeApi'
import { article } from '../../test/fixtures'
import { readerServer } from '../../test/readerServer'
import { renderApp } from '../../test/renderApp'

// jsdom has no layout: the article body is given a 2,000 px height starting 100 px down the page.
const bodyTop = 100
const bodyHeight = 2000

function scrollWindowTo(y: number) {
  Object.defineProperty(window, 'scrollY', { configurable: true, value: y })
  fireEvent.scroll(window)
}

function hidePage() {
  vi.spyOn(Document.prototype, 'visibilityState', 'get').mockReturnValue('hidden')
  fireEvent(document, new Event('visibilitychange'))
}

/** Progress for a scroll position, worked out by hand from the layout above and jsdom's 768 px window. */
const at1000 = 83 // (1000 + 768 - 100) / 2000
const at1200 = 93 // (1200 + 768 - 100) / 2000

const progressSaves = (calls: RecordedCall[]) =>
  calls
    .filter((c) => c.method === 'PATCH')
    .map((c) => (c.body as { progressPercent: number }).progressPercent)

beforeEach(() => {
  vi.spyOn(HTMLElement.prototype, 'getBoundingClientRect').mockImplementation(function (
    this: HTMLElement,
  ) {
    const isBody = this.classList.contains('article-body')
    const top = isBody ? bodyTop - window.scrollY : 0
    const height = isBody ? bodyHeight : 0
    return DOMRect.fromRect({ y: top, height })
  })
})

afterEach(() => {
  Object.defineProperty(window, 'scrollY', { configurable: true, value: 0 })
})

async function openArticle(progressPercent: number) {
  const server = readerServer(article(1, { progressPercent }))
  const api = fakeApi(server.handlers)
  const app = renderApp('/articles/1')
  await screen.findByText('The first paragraph.')
  return { ...api, ...app }
}

describe('reading progress', () => {
  test('reopens where reading stopped, without saving anything yet', async () => {
    const { calls } = await openArticle(50)

    // Half the body (1,000 px) ends at the bottom of the window: 100 + 1000 - 768.
    expect(window.scrollTo).toHaveBeenCalledWith(0, 332)
    expect(progressSaves(calls)).toEqual([])
  })

  test.each([0, 100])('an article at %i%% opens at the top', async (progressPercent) => {
    await openArticle(progressPercent)

    expect(window.scrollTo).toHaveBeenCalledWith(0, 0)
  })

  test('saves while scrolling at most once per interval, and the last position on leaving', async () => {
    const { calls } = await openArticle(0)

    scrollWindowTo(1000)
    await waitFor(() => expect(progressSaves(calls)).toEqual([at1000]))
    scrollWindowTo(1200)
    // Within the interval: held back.
    expect(progressSaves(calls)).toEqual([at1000])

    fireEvent.click(screen.getByRole('link', { name: 'Back' }))

    await waitFor(() => expect(progressSaves(calls)).toEqual([at1000, at1200]))
  })

  test('sends the held-back position when the page is hidden', async () => {
    const { calls } = await openArticle(0)

    scrollWindowTo(1000)
    await waitFor(() => expect(progressSaves(calls)).toEqual([at1000]))
    scrollWindowTo(1200)
    hidePage()

    await waitFor(() => expect(progressSaves(calls)).toEqual([at1000, at1200]))
  })

  test('the position the server already has is not sent again', async () => {
    const { calls } = await openArticle(at1000)

    scrollWindowTo(1000)
    scrollWindowTo(1200)
    hidePage()

    // Only the later, different position went out.
    await waitFor(() => expect(progressSaves(calls)).toEqual([at1200]))
  })

  test('a failed save is sent again, even for the same position', async () => {
    let failNext = true
    const { calls } = fakeApi({
      ...readerServer(article(1)).handlers,
      'PATCH /api/articles/1': () => {
        if (!failNext) return json(200, article(1, { progressPercent: at1000 }))
        failNext = false
        return json(500, { title: 'Server error' })
      },
    })
    renderApp('/articles/1')
    await screen.findByText('The first paragraph.')

    scrollWindowTo(1000)
    await waitFor(() => expect(progressSaves(calls)).toEqual([at1000]))
    // The request is recorded before its failure is handled; let that finish first.
    await new Promise((resolve) => setTimeout(resolve, 0))
    scrollWindowTo(1000)
    hidePage()

    await waitFor(() => expect(progressSaves(calls)).toEqual([at1000, at1000]))
  })

  test('applies fresher server progress if it arrives before the user scrolls', async () => {
    const server = readerServer(article(1, { progressPercent: 0 }))
    let calls = 0
    fakeApi({
      ...server.handlers,
      'GET /api/articles/1': () => {
        calls += 1
        return json(200, article(1, { progressPercent: calls === 1 ? 0 : 50 }))
      },
    })
    const { queryClient } = renderApp('/articles/1')
    await screen.findByText('The first paragraph.')
    expect(window.scrollTo).toHaveBeenCalledWith(0, 0)

    await queryClient.refetchQueries({ queryKey: ['articles', 'detail', 1] })
    await waitFor(() => expect(window.scrollTo).toHaveBeenCalledWith(0, 332))
  })
})
