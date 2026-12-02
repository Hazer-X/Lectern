import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, test } from 'vitest'
import { fakeApi, json } from '../../test/fakeApi'
import { article } from '../../test/fixtures'
import { press } from '../../test/keyboard'
import { highlight, readerServer } from '../../test/readerServer'
import { renderApp } from '../../test/renderApp'

// Article 1's text is "The first paragraph.A section" (a paragraph, then a heading).

/** Selects `text` in the article, like dragging over it, and lets the page see the change. */
function select(text: string): void {
  const body = document.querySelector('.article-body')!
  const walker = document.createTreeWalker(body, NodeFilter.SHOW_TEXT)
  for (let node = walker.nextNode(); node; node = walker.nextNode()) {
    const at = node.textContent!.indexOf(text)
    if (at === -1) continue
    const range = document.createRange()
    range.setStart(node, at)
    range.setEnd(node, at + text.length)
    document.getSelection()!.removeAllRanges()
    document.getSelection()!.addRange(range)
    fireEvent(document, new Event('selectionchange'))
    return
  }
  throw new Error(`“${text}” is not in the article.`)
}

const toolbar = () => screen.getByRole('group', { name: 'Highlight the selected text' })
const markedText = (text: string) => screen.findByText(text, { selector: 'mark' })

async function openReader(server: ReturnType<typeof readerServer>) {
  const api = fakeApi(server.handlers)
  const app = renderApp('/articles/1')
  await screen.findByText(/paragraph/)
  return { ...api, ...app }
}

afterEach(() => {
  document.getSelection()?.removeAllRanges()
})

describe('highlights in the reader', () => {
  test('saved highlights are marked in the text, with notes shown', async () => {
    await openReader(readerServer(article(1), [highlight(1, { color: 'Green', note: 'Why.' })]))

    const mark = await markedText('first')
    expect(mark).toHaveAttribute('data-color', 'green')
    expect(mark).toHaveAttribute('data-note')
    expect(screen.getByRole('button', { name: 'Highlights (1)' })).toBeEnabled()
  })

  test('selecting text and choosing a colour saves a highlight', async () => {
    const { calls } = await openReader(readerServer(article(1)))

    select('first paragraph')
    fireEvent.click(within(toolbar()).getByRole('button', { name: 'Highlight in green' }))

    expect(await markedText('first paragraph')).toHaveAttribute('data-color', 'green')
    expect(calls.find((c) => c.method === 'POST')?.body).toEqual({
      quote: 'first paragraph',
      prefix: 'The ',
      suffix: '.A section',
      startOffset: 4,
      endOffset: 19,
      color: 'Green',
      note: null,
    })
    expect(screen.queryByRole('group', { name: 'Highlight the selected text' })).toBeNull()
    expect(document.getSelection()!.isCollapsed).toBe(true)
  })

  test('a tap on the toolbar still works when the phone clears the selection first', async () => {
    const { calls } = await openReader(readerServer(article(1)))
    select('first')
    const button = within(toolbar()).getByRole('button', { name: 'Highlight in blue' })

    fireEvent.pointerDown(button)
    document.getSelection()!.removeAllRanges()
    fireEvent(document, new Event('selectionchange'))
    fireEvent.click(button)

    expect(await markedText('first')).toHaveAttribute('data-color', 'blue')
    expect(calls.filter((c) => c.method === 'POST')).toHaveLength(1)
  })

  test('surrounding spaces are left out of a highlight', async () => {
    const { calls } = await openReader(readerServer(article(1)))

    select(' first ')
    press('h')

    await markedText('first')
    expect(calls.find((c) => c.method === 'POST')?.body).toMatchObject({
      quote: 'first',
      startOffset: 4,
      endOffset: 9,
      color: 'Yellow',
    })
  })

  test('nothing is offered for text outside the article', async () => {
    await openReader(readerServer(article(1)))
    const title = screen.getByRole('heading', { level: 1 })
    const range = document.createRange()
    range.selectNodeContents(title)
    document.getSelection()!.addRange(range)

    fireEvent(document, new Event('selectionchange'))

    expect(screen.queryByRole('group', { name: 'Highlight the selected text' })).toBeNull()
  })

  test('"Highlight and add a note" opens the new highlight with the note field ready', async () => {
    await openReader(readerServer(article(1)))

    select('section')
    fireEvent.click(within(toolbar()).getByRole('button', { name: 'Highlight and add a note' }))

    const dialog = await screen.findByRole('dialog', { name: 'Highlight' })
    expect(within(dialog).getByRole('textbox', { name: 'Note' })).toHaveFocus()
    expect(within(dialog).getByText('section')).toBeInTheDocument()
  })

  test('clicking a highlight opens it, and its note and colour can be changed', async () => {
    const { calls } = await openReader(readerServer(article(1), [highlight(1)]))

    fireEvent.click(await markedText('first'))
    const dialog = screen.getByRole('dialog', { name: 'Highlight' })
    fireEvent.change(within(dialog).getByRole('textbox', { name: 'Note' }), {
      target: { value: 'A note.' },
    })
    fireEvent.click(within(dialog).getByRole('radio', { name: 'Pink' }))
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    const mark = await markedText('first')
    await waitFor(() => expect(mark).toHaveAttribute('data-color', 'pink'))
    expect(mark).toHaveAttribute('data-note')
    expect(calls.find((c) => c.method === 'PATCH')?.body).toEqual({
      color: 'Pink',
      note: 'A note.',
    })
  })

  test('a highlight can be deleted', async () => {
    const { calls } = await openReader(readerServer(article(1), [highlight(1)]))

    fireEvent.click(await markedText('first'))
    fireEvent.click(screen.getByRole('button', { name: 'Delete highlight' }))

    await waitFor(() => expect(screen.queryByText('first', { selector: 'mark' })).toBeNull())
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(calls.some((c) => c.method === 'DELETE' && c.path === '/api/highlights/1')).toBe(true)
  })

  test('a refused highlight explains why and keeps the selection', async () => {
    const server = readerServer(article(1))
    await openReader({
      ...server,
      handlers: {
        ...server.handlers,
        'POST /api/articles/1/highlights': () => json(409, { title: 'Too many highlights.' }),
      },
    })

    select('first')
    fireEvent.click(within(toolbar()).getByRole('button', { name: 'Highlight in yellow' }))

    expect(await within(toolbar()).findByRole('alert')).toHaveTextContent('Too many highlights.')
    expect(document.getSelection()!.toString()).toBe('first')
  })

  test('Esc with text selected only unselects it', async () => {
    const { router } = await openReader(readerServer(article(1)))

    select('first')
    press('Escape')

    expect(document.getSelection()!.isCollapsed).toBe(true)
    expect(router.state.location.pathname).toBe('/articles/1')
  })
})

describe('the highlights list', () => {
  test('lists every highlight with its note, and says which can no longer be found', async () => {
    await openReader(
      readerServer(article(1), [
        highlight(1, { note: 'Why it matters.' }),
        highlight(2, { quote: 'words that were removed', prefix: null, suffix: null }),
      ]),
    )

    fireEvent.click(await screen.findByRole('button', { name: 'Highlights (2)' }))

    const items = within(screen.getByRole('dialog', { name: 'Highlights' })).getAllByRole(
      'listitem',
    )
    expect(items[0]).toHaveTextContent('first')
    expect(items[0]).toHaveTextContent('Why it matters.')
    expect(items[1]).toHaveTextContent("This passage is no longer in the article's text.")
    expect(within(items[1]!).queryByRole('button', { name: 'Go to' })).toBeNull()
  })

  test('"Go to" puts focus on the highlight, and Enter there opens it', async () => {
    await openReader(readerServer(article(1), [highlight(1)]))

    fireEvent.click(await screen.findByRole('button', { name: 'Highlights (1)' }))
    fireEvent.click(screen.getByRole('button', { name: 'Go to' }))

    const mark = await markedText('first')
    expect(mark).toHaveFocus()
    expect(screen.queryByRole('dialog')).toBeNull()
    press('Enter')
    expect(await screen.findByRole('dialog', { name: 'Highlight' })).toBeInTheDocument()
  })

  test('a highlight can be edited from the list', async () => {
    await openReader(readerServer(article(1), [highlight(1, { note: 'Old note.' })]))

    fireEvent.click(await screen.findByRole('button', { name: 'Highlights (1)' }))
    fireEvent.click(screen.getByRole('button', { name: 'Edit' }))

    const dialog = await screen.findByRole('dialog', { name: 'Highlight' })
    expect(within(dialog).getByRole('textbox', { name: 'Note' })).toHaveValue('Old note.')
    expect(screen.queryByRole('dialog', { name: 'Highlights' })).toBeNull()
  })

  test('says how to start when there are none', async () => {
    await openReader(readerServer(article(1)))

    fireEvent.click(await screen.findByRole('button', { name: 'Highlights (0)' }))

    expect(screen.getByText(/^No highlights yet\./)).toBeInTheDocument()
  })
})
