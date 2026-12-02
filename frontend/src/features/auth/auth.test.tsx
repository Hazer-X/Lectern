import { fireEvent, screen, waitFor } from '@testing-library/react'
import { describe, expect, test } from 'vitest'
import { fakeApi, json } from '../../test/fakeApi'
import { renderApp } from '../../test/renderApp'
import { safeReturnTo } from './api'

const alice = { id: '1', userName: 'alice', isAdmin: true }

/**
 * Remembers sign-in state like the real Api: /me answers alice after a successful login or register and 401 after
 * logout. A fake whose /me ignored sign-in would bounce the app back to /login on its background refetch of /me.
 */
function authServer({ signedIn = false } = {}) {
  let isSignedIn = signedIn
  const signIn = () => {
    isSignedIn = true
    return json(200, alice)
  }
  return {
    'GET /api/auth/me': () => (isSignedIn ? json(200, alice) : json(401)),
    'POST /api/auth/login': signIn,
    'POST /api/auth/register': signIn,
    'POST /api/auth/logout': () => {
      isSignedIn = false
      return new Response(null, { status: 204 })
    },
  }
}

function fillAndSubmit(userName: string, password: string, submit: string) {
  fireEvent.change(screen.getByLabelText('Username'), { target: { value: userName } })
  fireEvent.change(screen.getByLabelText('Password'), { target: { value: password } })
  fireEvent.click(screen.getByRole('button', { name: submit }))
}

describe('signing in', () => {
  test('a signed-out visitor is sent to sign in, then back to where they were going', async () => {
    const { calls } = fakeApi(authServer())
    const { router } = renderApp('/')

    await screen.findByRole('heading', { name: 'Sign in' })
    expect(router.state.location.search).toBe('?returnTo=%2F')

    fillAndSubmit('alice', 'correct horse battery', 'Sign in')

    expect(await screen.findByRole('heading', { name: 'Inbox' })).toBeInTheDocument()
    expect(screen.getByText('alice')).toBeInTheDocument()
    const login = calls.find((c) => c.path === '/api/auth/login')
    expect(login?.headers['X-XSRF-TOKEN']).toBe('test-antiforgery-token')
    expect(login?.body).toEqual({
      userName: 'alice',
      password: 'correct horse battery',
      rememberMe: false,
    })
  })

  test('a wrong password shows the server message in an alert', async () => {
    fakeApi({ 'POST /api/auth/login': () => json(401, { title: 'Invalid username or password.' }) })
    renderApp('/login')

    fillAndSubmit('alice', 'wrong password', 'Sign in')

    expect(await screen.findByRole('alert')).toHaveTextContent('Invalid username or password.')
  })

  test('too many attempts get a friendly message', async () => {
    fakeApi({ 'POST /api/auth/login': () => json(429) })
    renderApp('/login')

    fillAndSubmit('alice', 'whatever', 'Sign in')

    expect(await screen.findByRole('alert')).toHaveTextContent('Too many attempts')
  })

  test('the create-account link appears only while registration is open', async () => {
    fakeApi({ 'GET /api/auth/options': () => json(200, { registrationOpen: true }) })
    renderApp('/login')

    expect(await screen.findByRole('link', { name: 'Create one' })).toHaveAttribute(
      'href',
      '/register',
    )
  })

  test('signing out returns to the sign-in page', async () => {
    fakeApi(authServer({ signedIn: true }))
    const { router } = renderApp('/')

    fireEvent.click(await screen.findByRole('button', { name: 'Sign out' }))

    expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/login')
  })

  test('a failed sign-out is reported', async () => {
    fakeApi({
      ...authServer({ signedIn: true }),
      'POST /api/auth/logout': () => json(500, { title: 'Server error' }),
    })
    renderApp('/')

    fireEvent.click(await screen.findByRole('button', { name: 'Sign out' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Sign-out failed. Server error')
  })
})

describe('single sign-on', () => {
  test('offers the provider when the server has one, keeping where the user was going', async () => {
    fakeApi({
      'GET /api/auth/options': () =>
        json(200, { registrationOpen: false, oidc: { displayName: 'Example SSO' } }),
    })
    renderApp('/login?returnTo=%2Farticles%2F5')

    const link = await screen.findByRole('link', { name: 'Sign in with Example SSO' })
    expect(link).toHaveAttribute('href', '/api/auth/oidc/login?returnTo=%2Farticles%2F5')

    fireEvent.click(screen.getByLabelText('Keep me signed in on this device'))
    expect(link).toHaveAttribute(
      'href',
      '/api/auth/oidc/login?returnTo=%2Farticles%2F5&rememberMe=true',
    )
  })

  test('is not offered when the server has none', async () => {
    fakeApi()
    renderApp('/login')

    await screen.findByRole('heading', { name: 'Sign in' })
    expect(screen.queryByRole('link', { name: /Sign in with/ })).not.toBeInTheDocument()
  })

  test('explains why a single sign-on attempt was refused', async () => {
    fakeApi()
    renderApp('/login?error=registration-closed')

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'That account is not registered here, and registration is closed.',
    )
  })
})

describe('registering', () => {
  test('the first user registers and lands in their library', async () => {
    const { calls } = fakeApi({
      ...authServer(),
      'GET /api/auth/options': () => json(200, { registrationOpen: true, oidc: null }),
    })
    renderApp('/register')
    await screen.findByRole('heading', { name: 'Create account' })

    fillAndSubmit('alice', 'correct horse battery', 'Create account')

    expect(await screen.findByRole('heading', { name: 'Inbox' })).toBeInTheDocument()
    expect(calls.some((c) => c.method === 'POST' && c.path === '/api/auth/register')).toBe(true)
  })

  test('says so when registration is closed', async () => {
    fakeApi()
    renderApp('/register')

    await waitFor(() =>
      expect(screen.getByText(/Registration is closed on this server/)).toBeInTheDocument(),
    )
    expect(screen.getByRole('button', { name: 'Create account' })).toBeDisabled()
  })

  test('shows the password rules from the server', async () => {
    fakeApi({
      'GET /api/auth/options': () => json(200, { registrationOpen: true }),
      'POST /api/auth/register': () =>
        json(400, {
          title: 'One or more validation errors occurred.',
          errors: { PasswordTooShort: ['Passwords must be at least 10 characters.'] },
        }),
    })
    renderApp('/register')
    await screen.findByRole('heading', { name: 'Create account' })

    fillAndSubmit('alice', 'short', 'Create account')

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Passwords must be at least 10 characters.',
    )
  })
})

describe('safeReturnTo', () => {
  test.each([
    ['/articles/5?x=1', '/articles/5?x=1'],
    [null, '/'],
    ['https://evil.example', '/'],
    ['//evil.example', '/'],
    ['/\\evil.example', '/'],
  ])('%s → %s', (input, expected) => {
    expect(safeReturnTo(input)).toBe(expected)
  })
})
