import { describe, expect, test, vi } from 'vitest'
import { fakeApi, json } from '../test/fakeApi'
import {
  ApiError,
  antiforgeryProblemType,
  api,
  errorMessage,
  resetAntiforgeryToken,
} from './client'

describe('api', () => {
  test('fetches the anti-forgery token once and sends it on every state-changing call', async () => {
    const { calls } = fakeApi({ 'POST /api/things': () => json(200, {}) })

    await api('/api/things', { method: 'POST', body: {} })
    await api('/api/things', { method: 'POST', body: {} })

    expect(calls.filter((c) => c.path === '/api/auth/antiforgery')).toHaveLength(1)
    expect(
      calls.filter((c) => c.path === '/api/things').map((c) => c.headers['X-XSRF-TOKEN']),
    ).toEqual(['test-antiforgery-token', 'test-antiforgery-token'])
  })

  test('fetches a new token after a reset (sign-in changes the token)', async () => {
    const { calls } = fakeApi({ 'POST /api/things': () => json(200, {}) })

    await api('/api/things', { method: 'POST' })
    resetAntiforgeryToken()
    await api('/api/things', { method: 'POST' })

    expect(calls.filter((c) => c.path === '/api/auth/antiforgery')).toHaveLength(2)
  })

  test('a rejected anti-forgery token is replaced and the call retried once', async () => {
    let tokens = 0
    const { calls } = fakeApi({
      'GET /api/auth/antiforgery': () => json(200, { token: `token-${++tokens}` }),
      'POST /api/things': (call) =>
        call.headers['X-XSRF-TOKEN'] === 'token-2'
          ? json(200, { ok: true })
          : json(400, { title: 'Bad token', type: antiforgeryProblemType }),
    })

    await expect(api('/api/things', { method: 'POST' })).resolves.toEqual({ ok: true })

    expect(calls.filter((c) => c.path === '/api/things')).toHaveLength(2)
  })

  test('does not retry more than once', async () => {
    const { calls } = fakeApi({
      'POST /api/things': () => json(400, { title: 'Bad token', type: antiforgeryProblemType }),
    })

    const error: unknown = await api('/api/things', { method: 'POST' }).catch((e: unknown) => e)

    expect(error).toMatchObject({ status: 400, type: antiforgeryProblemType })
    expect(calls.filter((c) => c.path === '/api/things')).toHaveLength(2)
  })

  test('other 400 answers are not retried', async () => {
    const { calls } = fakeApi({
      'POST /api/things': () => json(400, { title: 'Invalid', errors: { a: ['Wrong.'] } }),
    })

    await api('/api/things', { method: 'POST' }).catch(() => undefined)

    expect(calls.filter((c) => c.path === '/api/things')).toHaveLength(1)
  })

  test('GET calls carry no anti-forgery header', async () => {
    const { calls } = fakeApi({ 'GET /api/things': () => json(200, []) })

    await api('/api/things')

    expect(calls).toHaveLength(1)
    expect(calls[0]?.headers['X-XSRF-TOKEN']).toBeUndefined()
  })

  test('FormData bodies skip the JSON content-type header and still carry the anti-forgery token', async () => {
    const { calls } = fakeApi({ 'POST /api/uploads': () => json(202, { id: 1 }) })
    const form = new FormData()
    form.append('source', 'Pocket')

    await api('/api/uploads', { method: 'POST', body: form })

    const upload = calls.find((c) => c.path === '/api/uploads')
    expect(upload?.headers['Content-Type']).toBeUndefined()
    expect(upload?.headers['X-XSRF-TOKEN']).toBe('test-antiforgery-token')
    expect(upload?.body).toBe(form)
  })

  test('turns a problem response into an ApiError', async () => {
    fakeApi({ 'GET /api/things': () => json(403, { title: 'Registration is closed.' }) })

    const error: unknown = await api('/api/things').catch((e: unknown) => e)

    expect(error).toBeInstanceOf(ApiError)
    expect(error).toMatchObject({ status: 403, title: 'Registration is closed.' })
  })
})

describe('errorMessage', () => {
  test('joins validation messages', () => {
    const error = new ApiError(400, 'Invalid', { a: ['First.'], b: ['Second.'] })
    expect(errorMessage(error)).toBe('First. Second.')
  })

  test('explains network failures', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new TypeError('Failed to fetch')))
    const error: unknown = await api('/api/things').catch((e: unknown) => e)
    expect(errorMessage(error)).toMatch(/Could not reach the server/)
  })
})
