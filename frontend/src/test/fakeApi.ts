import { vi } from 'vitest'
import { defaultSettings } from '../features/settings/api'

export interface RecordedCall {
  method: string
  path: string
  headers: Record<string, string>
  body: unknown
}

export type Handler = (call: RecordedCall) => Response | Promise<Response>

export function json(status: number, body?: unknown): Response {
  return new Response(body === undefined ? null : JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  })
}

const defaults: Record<string, Handler> = {
  'GET /api/auth/antiforgery': () => json(200, { token: 'test-antiforgery-token' }),
  'GET /api/auth/options': () => json(200, { registrationOpen: false, oidc: null }),
  'GET /api/auth/me': () => json(401, { title: 'Unauthorized' }),
  // An empty library, so signed-in pages render without extra setup.
  'GET /api/articles': () => json(200, { items: [], nextCursor: null }),
  'GET /api/tags': () => json(200, []),
  'GET /api/imports': () => json(200, []),
  'GET /api/tokens': () => json(200, []),
  'GET /api/settings': () => json(200, defaultSettings),
}

/**
 * Replaces fetch with handlers keyed by "METHOD /path" (on top of signed-out defaults) and records every call.
 * A key with a query string must match exactly; otherwise the path alone matches. Unknown routes answer 404.
 */
export function fakeApi(handlers: Record<string, Handler> = {}): { calls: RecordedCall[] } {
  const routes = { ...defaults, ...handlers }
  const calls: RecordedCall[] = []
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const call: RecordedCall = {
        method: init?.method ?? 'GET',
        path: String(input),
        headers: { ...(init?.headers as Record<string, string> | undefined) },
        body:
          init?.body instanceof FormData
            ? init.body
            : typeof init?.body === 'string'
              ? JSON.parse(init.body)
              : undefined,
      }
      calls.push(call)
      const handler =
        routes[`${call.method} ${call.path}`] ??
        routes[`${call.method} ${call.path.split('?')[0]}`] ??
        (() => json(404, { title: 'Not Found' }))
      return handler(call)
    }),
  )
  return { calls }
}
