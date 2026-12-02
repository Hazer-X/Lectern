import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { describe, expect, test, vi } from 'vitest'
import { formatDate } from '../../components/formatDate'
import { fakeApi, json } from '../../test/fakeApi'
import { signedIn } from '../../test/fixtures'
import { renderApp } from '../../test/renderApp'
import type { ApiToken } from './api'

function token(id: number, overrides: Partial<ApiToken> = {}): ApiToken {
  return {
    id,
    name: `Token ${id}`,
    createdAt: '2026-11-01T10:00:00Z',
    lastUsedAt: null,
    ...overrides,
  }
}

const tokenList = () => screen.findByRole('list', { name: 'Your API tokens' })

/** Settings with a server that keeps tokens in memory. */
function tokenServer(initial: ApiToken[] = []) {
  let tokens = initial
  return fakeApi({
    ...signedIn,
    'GET /api/tokens': () => json(200, tokens),
    'POST /api/tokens': (call) => {
      const { name } = call.body as { name: string }
      tokens = [token(9, { name }), ...tokens]
      return json(200, { id: 9, name, token: 'lec_secret-value' })
    },
    'DELETE /api/tokens/5': () => {
      tokens = tokens.filter((t) => t.id !== 5)
      return new Response(null, { status: 204 })
    },
  })
}

describe('settings: API tokens', () => {
  test('lists tokens with when they were created and last used', async () => {
    tokenServer([
      token(5, { name: 'iPhone Shortcut', lastUsedAt: '2026-12-01T08:00:00Z' }),
      token(6, { name: 'Script' }),
    ])
    renderApp('/settings')

    const list = await tokenList()
    const [first, second] = within(list).getAllByRole('listitem')
    expect(first).toHaveTextContent('iPhone Shortcut')
    expect(first).toHaveTextContent(
      `Created ${formatDate('2026-11-01T10:00:00Z')} · Last used ${formatDate('2026-12-01T08:00:00Z')}`,
    )
    expect(second).toHaveTextContent('Never used')
  })

  test('creates a token, shows its secret once, and adds it to the list', async () => {
    const { calls } = tokenServer()
    renderApp('/settings')
    expect(await screen.findByText('No tokens yet.')).toBeInTheDocument()

    fireEvent.change(screen.getByLabelText('Token name'), { target: { value: '  iPhone  ' } })
    fireEvent.click(screen.getByRole('button', { name: 'Create token' }))

    const secret = await screen.findByLabelText('New token “iPhone”')
    expect(secret).toHaveValue('lec_secret-value')
    expect(secret).toHaveAttribute('readonly')
    expect(secret).toHaveFocus()
    expect(secret).toHaveAccessibleDescription("Copy it now. It won't be shown again.")
    expect(screen.getByLabelText('Token name')).toHaveValue('')

    const post = calls.find((c) => c.method === 'POST' && c.path === '/api/tokens')
    expect(post?.body).toEqual({ name: 'iPhone' })
    expect(post?.headers['X-XSRF-TOKEN']).toBe('test-antiforgery-token')
    expect(within(await tokenList()).getByText('iPhone')).toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'Done' }))
    await waitFor(() => expect(screen.queryByLabelText('New token “iPhone”')).toBeNull())
    expect(screen.queryByDisplayValue('lec_secret-value')).toBeNull()
  })

  test('copies the new token, or selects it when the clipboard is blocked', async () => {
    tokenServer()
    const writeText = vi
      .fn()
      .mockResolvedValueOnce(undefined)
      .mockRejectedValueOnce(new Error('no'))
    Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true })
    renderApp('/settings')

    fireEvent.change(await screen.findByLabelText('Token name'), { target: { value: 'Script' } })
    fireEvent.click(screen.getByRole('button', { name: 'Create token' }))
    const copy = await screen.findByRole('button', { name: 'Copy token' })

    fireEvent.click(copy)
    expect(await screen.findByText('Copied.')).toBeInTheDocument()
    expect(writeText).toHaveBeenCalledWith('lec_secret-value')

    fireEvent.click(copy)
    expect(await screen.findByText(/Copying was blocked/)).toBeInTheDocument()
    const secret = screen.getByLabelText<HTMLInputElement>('New token “Script”')
    expect(secret.selectionStart).toBe(0)
    expect(secret.selectionEnd).toBe('lec_secret-value'.length)
  })

  test('selects the token when the page has no clipboard (plain HTTP)', async () => {
    tokenServer()
    Object.defineProperty(navigator, 'clipboard', { value: undefined, configurable: true })
    renderApp('/settings')

    fireEvent.change(await screen.findByLabelText('Token name'), { target: { value: 'Script' } })
    fireEvent.click(screen.getByRole('button', { name: 'Create token' }))
    const secret = await screen.findByLabelText<HTMLInputElement>('New token “Script”')
    secret.setSelectionRange(0, 0)
    fireEvent.click(screen.getByRole('button', { name: 'Copy token' }))

    expect(await screen.findByText(/Copying was blocked/)).toBeInTheDocument()
    expect(secret.selectionEnd).toBe('lec_secret-value'.length)
  })

  test('shows why the server refused a token name', async () => {
    fakeApi({
      ...signedIn,
      'POST /api/tokens': () =>
        json(400, {
          title: 'One or more validation errors occurred.',
          errors: { name: ['A name of 1 to 100 characters is required.'] },
        }),
    })
    renderApp('/settings')

    fireEvent.change(await screen.findByLabelText('Token name'), { target: { value: 'x' } })
    fireEvent.click(screen.getByRole('button', { name: 'Create token' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'A name of 1 to 100 characters is required.',
    )
  })

  test('revokes a token only after confirming', async () => {
    const { calls } = tokenServer([token(5, { name: 'Old phone' })])
    const confirm = vi.spyOn(window, 'confirm').mockReturnValueOnce(false).mockReturnValueOnce(true)
    renderApp('/settings')
    const revoke = await screen.findByRole('button', { name: 'Revoke “Old phone”' })

    fireEvent.click(revoke)
    expect(calls.some((c) => c.method === 'DELETE')).toBe(false)

    fireEvent.click(revoke)
    expect(confirm).toHaveBeenLastCalledWith(
      'Revoke “Old phone”? Anything using it stops saving links.',
    )
    await waitFor(() => expect(screen.queryByText('Old phone')).toBeNull())
    expect(calls.filter((c) => c.method === 'DELETE').map((c) => c.path)).toEqual(['/api/tokens/5'])
    expect(screen.getByText('No tokens yet.')).toBeInTheDocument()
  })
})
