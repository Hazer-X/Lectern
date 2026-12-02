/** An error response from the Api (ASP.NET Core ProblemDetails). */
export class ApiError extends Error {
  readonly status: number
  readonly title: string
  /** Validation messages by field, when the Api returned a validation problem. */
  readonly errors: Record<string, string[]>
  /** The ProblemDetails `type`, when the Api sent one. */
  readonly type: string | undefined

  constructor(status: number, title: string, errors: Record<string, string[]> = {}, type?: string) {
    super(title)
    this.name = 'ApiError'
    this.status = status
    this.title = title
    this.errors = errors
    this.type = type
  }
}

type Method = 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE'

export const antiforgeryHeader = 'X-XSRF-TOKEN'

/** ProblemDetails type the Api uses when it rejects the anti-forgery token. */
export const antiforgeryProblemType = 'urn:lectern:problem:antiforgery'

// The anti-forgery token is tied to the signed-in user, so auth changes must call resetAntiforgeryToken().
let antiforgeryToken: Promise<string> | null = null

export function resetAntiforgeryToken(): void {
  antiforgeryToken = null
}

function getAntiforgeryToken(): Promise<string> {
  antiforgeryToken ??= api<{ token: string }>('/api/auth/antiforgery').then(
    (response) => response.token,
    (error: unknown) => {
      antiforgeryToken = null
      throw error
    },
  )
  return antiforgeryToken
}

interface RequestOptions {
  method?: Method
  body?: unknown
  /** Lets the request finish after the page is closed (small bodies only). */
  keepalive?: boolean
}

/**
 * Calls the Api on the same origin (cookies included). State-changing calls carry the anti-forgery header.
 * Throws ApiError for non-2xx responses.
 */
export async function api<T>(path: string, options: RequestOptions = {}): Promise<T> {
  try {
    return await send<T>(path, options)
  } catch (error) {
    // The cached token goes stale when the session ends elsewhere (expiry, another tab, a server restart).
    // Fetch a fresh one and try once more.
    if (error instanceof ApiError && error.type === antiforgeryProblemType) {
      resetAntiforgeryToken()
      return send<T>(path, options)
    }
    throw error
  }
}

async function send<T>(path: string, options: RequestOptions): Promise<T> {
  const method = options.method ?? 'GET'
  const isFormData = options.body instanceof FormData
  const headers: Record<string, string> = { Accept: 'application/json' }
  if (options.body !== undefined && !isFormData) headers['Content-Type'] = 'application/json'
  if (method !== 'GET') headers[antiforgeryHeader] = await getAntiforgeryToken()

  const response = await fetch(path, {
    method,
    headers,
    credentials: 'same-origin',
    body:
      options.body === undefined
        ? undefined
        : isFormData
          ? (options.body as FormData)
          : JSON.stringify(options.body),
    keepalive: options.keepalive,
  })
  if (!response.ok) throw await toApiError(response)
  return response.status === 204 ? (undefined as T) : ((await response.json()) as T)
}

async function toApiError(response: Response): Promise<ApiError> {
  const problem = (await response.json().catch(() => ({}))) as {
    title?: string
    type?: string
    errors?: Record<string, string[]>
  }
  return new ApiError(
    response.status,
    problem.title ?? response.statusText,
    problem.errors,
    problem.type,
  )
}

/** A sentence to show the user for any error thrown by api(), or a message the page already has. */
export function errorMessage(error: unknown): string {
  if (typeof error === 'string') return error
  if (!(error instanceof ApiError))
    return 'Could not reach the server. Check your connection and try again.'
  if (error.status === 429) return 'Too many attempts. Wait a minute and try again.'
  const details = Object.values(error.errors).flat()
  return details.length > 0 ? details.join(' ') : error.title
}
