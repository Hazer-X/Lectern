import { fireEvent, screen, waitFor } from '@testing-library/react'
import { describe, expect, test } from 'vitest'
import { fakeApi, json, type RecordedCall } from '../../test/fakeApi'
import { article, signedIn } from '../../test/fixtures'
import { readerServer } from '../../test/readerServer'
import { renderApp } from '../../test/renderApp'
import { defaultSettings, settingsSaveDelay, type ReaderSettings } from './api'
import { applyStoredTheme } from './theme'

const theme = () => document.documentElement.dataset.theme
/** The article text's font (index.css maps data-font to a font stack), size and line width. */
function textStyle() {
  const body = document.querySelector<HTMLElement>('.article-body')!
  return { font: body.dataset.font, size: body.style.fontSize, width: body.style.maxWidth }
}
const settingsSaves = (calls: RecordedCall[]) =>
  calls.filter((c) => c.method === 'PUT' && c.path === '/api/settings').map((c) => c.body)

/** The reader on article 1, with settings the server keeps (or refuses with `refuse`). */
async function openReader(saved: Partial<ReaderSettings> = {}, refuse?: () => Response) {
  let current: ReaderSettings = { ...defaultSettings, ...saved }
  const api = fakeApi({
    ...readerServer(article(1)).handlers,
    'GET /api/settings': () => json(200, current),
    'PUT /api/settings': (call) => {
      if (refuse) return refuse()
      current = call.body as ReaderSettings
      return json(200, current)
    },
  })
  renderApp('/articles/1')
  await screen.findByText('The first paragraph.')
  fireEvent.click(screen.getByRole('button', { name: 'Reader settings' }))
  return api
}

describe('reader settings', () => {
  test("the user's theme applies to every signed-in page and is remembered for the next visit", async () => {
    fakeApi({
      ...signedIn,
      'GET /api/settings': () => json(200, { ...defaultSettings, theme: 'Dark' }),
    })
    renderApp('/')

    await waitFor(() => expect(theme()).toBe('dark'))
    expect(localStorage.getItem('lectern.theme')).toBe('Dark')
  })

  test.each([
    ['Sepia', 'sepia'],
    ['Purple', undefined],
    [null, undefined],
  ])('a remembered theme %s applies before the app starts: %s', (stored, applied) => {
    if (stored) localStorage.setItem('lectern.theme', stored)

    applyStoredTheme()

    expect(theme()).toBe(applied)
  })

  test('the reader starts with the saved text settings', async () => {
    await openReader({ fontFamily: 'Mono', fontSize: 24, lineWidth: 50 })

    expect(textStyle()).toEqual({ font: 'mono', size: '24px', width: '50ch' })
    expect(screen.getByRole('radio', { name: 'Monospace' })).toBeChecked()
    expect(screen.getByRole('slider', { name: 'Text size' })).toHaveAttribute(
      'aria-valuetext',
      '24 pixels',
    )
  })

  test('changes show at once and are saved together once they pause', async () => {
    const { calls } = await openReader()
    expect(screen.getByRole('button', { name: 'Reader settings' })).toHaveAttribute(
      'aria-expanded',
      'true',
    )

    fireEvent.click(screen.getByRole('radio', { name: 'Dark' }))
    fireEvent.click(screen.getByRole('radio', { name: 'Sans-serif' }))
    fireEvent.change(screen.getByRole('slider', { name: 'Text size' }), { target: { value: '20' } })
    fireEvent.change(screen.getByRole('slider', { name: 'Line width' }), {
      target: { value: '60' },
    })

    await waitFor(() => expect(theme()).toBe('dark'))
    expect(textStyle()).toEqual({ font: 'sans', size: '20px', width: '60ch' })
    expect(settingsSaves(calls)).toEqual([])

    await waitFor(() =>
      expect(settingsSaves(calls)).toEqual([
        { theme: 'Dark', fontFamily: 'Sans', fontSize: 20, lineWidth: 60 },
      ]),
    )
  })

  test('closing the panel sends a waiting change straight away', async () => {
    const { calls } = await openReader()

    fireEvent.click(screen.getByRole('radio', { name: 'Sepia' }))
    fireEvent.click(screen.getByRole('button', { name: 'Reader settings' }))

    expect(screen.queryByRole('radio', { name: 'Sepia' })).not.toBeInTheDocument()
    await waitFor(
      () => expect(settingsSaves(calls)).toEqual([{ ...defaultSettings, theme: 'Sepia' }]),
      {
        timeout: settingsSaveDelay / 2,
      },
    )
  })

  test('settings that could not load cannot be changed (a save would reset the others)', async () => {
    fakeApi({
      ...readerServer(article(1)).handlers,
      'GET /api/settings': () => json(500, { title: 'Server error' }),
    })
    renderApp('/articles/1')
    await screen.findByText('The first paragraph.')

    fireEvent.click(screen.getByRole('button', { name: 'Reader settings' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Server error')
    expect(screen.queryByRole('radio')).not.toBeInTheDocument()
    // The article still reads with the default text settings.
    expect(textStyle()).toEqual({ font: 'serif', size: '18px', width: '70ch' })
  })

  test('when the server refuses, says why and goes back to the saved settings', async () => {
    await openReader({ theme: 'Light' }, () =>
      json(400, { title: 'Invalid', errors: { theme: ['Choose system, light, dark or sepia.'] } }),
    )

    fireEvent.click(screen.getByRole('radio', { name: 'Dark' }))
    await waitFor(() => expect(theme()).toBe('dark'))

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Choose system, light, dark or sepia.',
    )
    await waitFor(() => expect(theme()).toBe('light'))
    expect(screen.getByRole('radio', { name: 'Light' })).toBeChecked()
  })
})
