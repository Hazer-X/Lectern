import { fireEvent, screen, within } from '@testing-library/react'
import { describe, expect, test } from 'vitest'
import { fakeApi } from '../test/fakeApi'
import { signedIn } from '../test/fixtures'
import { press } from '../test/keyboard'
import { renderApp } from '../test/renderApp'

describe('shortcut help', () => {
  test('? lists the shortcuts, and Close hides them again', async () => {
    fakeApi(signedIn)
    renderApp('/')
    await screen.findByRole('heading', { level: 1, name: 'Inbox' })

    press('?')

    const dialog = await screen.findByRole('dialog', { name: 'Keyboard shortcuts' })
    expect(within(dialog).getByText('Next article')).toBeInTheDocument()
    fireEvent.click(within(dialog).getByRole('button', { name: 'Close' }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  test('the header button opens the same list', async () => {
    fakeApi(signedIn)
    renderApp('/')

    fireEvent.click(await screen.findByRole('button', { name: 'Keyboard shortcuts' }))

    expect(screen.getByRole('dialog', { name: 'Keyboard shortcuts' })).toBeInTheDocument()
  })

  test('? typed into a field is just text', async () => {
    fakeApi(signedIn)
    renderApp('/')
    const search = await screen.findByRole('searchbox', { name: 'Search' })
    search.focus()

    press('?')

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })
})
