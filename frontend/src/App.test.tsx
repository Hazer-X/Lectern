import { screen } from '@testing-library/react'
import { describe, expect, test } from 'vitest'
import { fakeApi } from './test/fakeApi'
import { signedIn } from './test/fixtures'
import { renderApp } from './test/renderApp'

describe('App shell', () => {
  test('renders the page heading inside the main landmark', async () => {
    fakeApi(signedIn)
    renderApp('/')

    const heading = await screen.findByRole('heading', { level: 1, name: 'Inbox' })
    expect(screen.getByRole('main')).toContainElement(heading)
  })

  test('offers a skip link that targets the main content', async () => {
    fakeApi(signedIn)
    renderApp('/')

    const skipLink = await screen.findByRole('link', { name: 'Skip to content' })
    expect(skipLink).toHaveAttribute('href', '#main')
    expect(screen.getByRole('main')).toHaveAttribute('id', 'main')
  })
})
