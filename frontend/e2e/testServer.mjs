import { createHash } from 'node:crypto'
import { existsSync, readFileSync, statSync } from 'node:fs'
import { createServer } from 'node:http'
import { extname, join, resolve } from 'node:path'

const distDir = resolve(import.meta.dirname, '..', 'dist')
const port = Number(process.env.PORT || 4173)
const xsrfToken = 'e2e-xsrf-token'
const authCookie = 'lectern.auth=e2e-session'

const csp =
  "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' https: data:; connect-src 'self'; " +
  "font-src 'self'; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'"

const mimeTypes = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.svg': 'image/svg+xml',
  '.png': 'image/png',
  '.ico': 'image/x-icon',
  '.webmanifest': 'application/manifest+json; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
}

const wideTableHtml =
  '<p>Offline reading keeps your saved articles available anywhere.</p>' +
  '<table><thead><tr>' +
  Array.from({ length: 12 }, (_, i) => `<th>Column ${i + 1}</th>`).join('') +
  '</tr></thead><tbody><tr>' +
  Array.from({ length: 12 }, (_, i) => `<td>Wide value number ${i + 1}</td>`).join('') +
  '</tr></tbody></table>' +
  '<p>The final paragraph of the offline guide.</p>'

let state = initialState()

function initialState() {
  return {
    nextId: 3,
    user: { id: '1', userName: 'alice', isAdmin: true },
    settings: { theme: 'System', fontFamily: 'Serif', fontSize: 18, lineWidth: 68 },
    articles: [
      {
        id: 1,
        url: 'https://example.com/offline-guide',
        title: 'Offline Reading Guide',
        siteName: 'example.com',
        excerpt: 'How Lectern works offline and on mobile devices.',
        leadImageUrl: null,
        readingMinutes: 4,
        savedAt: '2026-12-01T10:00:00Z',
        status: 'Ready',
        failureReason: null,
        isArchived: false,
        isFavorite: false,
        progressPercent: 0,
        tags: [],
      },
      {
        id: 2,
        url: 'https://example.com/second-story',
        title: 'Second Story',
        siteName: 'example.com',
        excerpt: 'A second saved article.',
        leadImageUrl: null,
        readingMinutes: 3,
        savedAt: '2026-11-30T10:00:00Z',
        status: 'Ready',
        failureReason: null,
        isArchived: false,
        isFavorite: true,
        progressPercent: 0,
        tags: [],
      },
    ],
    contents: new Map([
      [
        1,
        {
          html: wideTableHtml,
          byline: 'Jane Writer',
          publishedAt: '2026-11-28T00:00:00Z',
          wordCount: 820,
          language: 'en',
          canonicalUrl: 'https://example.com/offline-guide',
        },
      ],
      [
        2,
        {
          html: '<p>Body of the second story.</p>',
          byline: null,
          publishedAt: null,
          wordCount: 300,
          language: 'en',
          canonicalUrl: 'https://example.com/second-story',
        },
      ],
    ]),
  }
}

function setSecurityHeaders(res) {
  res.setHeader('Content-Security-Policy', csp)
  res.setHeader('X-Content-Type-Options', 'nosniff')
  res.setHeader('X-Frame-Options', 'DENY')
  res.setHeader('Referrer-Policy', 'no-referrer')
  res.setHeader('Cross-Origin-Opener-Policy', 'same-origin')
}

function sendJson(res, status, data, extraHeaders = {}) {
  const body = JSON.stringify(data)
  res.writeHead(status, { 'Content-Type': 'application/json; charset=utf-8', ...extraHeaders })
  res.end(body)
}

async function readJson(req) {
  const chunks = []
  for await (const chunk of req) chunks.push(chunk)
  const raw = Buffer.concat(chunks).toString('utf8')
  return raw ? JSON.parse(raw) : {}
}

function isSignedIn(req) {
  return (req.headers.cookie ?? '').includes(authCookie)
}

function serveStatic(res, pathname) {
  const safePath = pathname === '/' ? '/index.html' : pathname
  const candidate = resolve(distDir, '.' + safePath)
  const target =
    candidate.startsWith(distDir) && existsSync(candidate) && statSync(candidate).isFile()
      ? candidate
      : join(distDir, 'index.html')

  const type = mimeTypes[extname(target)] ?? 'application/octet-stream'
  const extra = target.endsWith('sw.js') ? { 'Cache-Control': 'no-cache' } : {}
  res.writeHead(200, { 'Content-Type': type, ...extra })
  res.end(readFileSync(target))
}

const server = createServer(async (req, res) => {
  setSecurityHeaders(res)
  const url = new URL(req.url ?? '/', `http://127.0.0.1:${port}`)
  const { pathname, searchParams } = url
  const method = req.method ?? 'GET'

  if (pathname === '/healthz') {
    res.writeHead(200, { 'Content-Type': 'text/plain' })
    res.end('ok')
    return
  }

  if (pathname === '/__test/reset' && method === 'POST') {
    state = initialState()
    res.writeHead(204)
    res.end()
    return
  }

  const testArticleMatch = pathname.match(/^\/__test\/articles\/(\d+)$/)
  if (testArticleMatch && method === 'GET') {
    const found = state.articles.find((a) => a.id === Number(testArticleMatch[1]))
    if (!found) return sendJson(res, 404, { title: 'Not found' })
    return sendJson(res, 200, found)
  }

  if (pathname.startsWith('/api/')) {
    if (method !== 'GET' && req.headers['x-xsrf-token'] !== xsrfToken) {
      return sendJson(res, 400, {
        title: 'Invalid anti-forgery token.',
        type: 'urn:lectern:problem:antiforgery',
      })
    }

    if (pathname === '/api/auth/antiforgery' && method === 'GET') {
      return sendJson(res, 200, { token: xsrfToken })
    }
    if (pathname === '/api/auth/options' && method === 'GET') {
      return sendJson(res, 200, { registrationOpen: false, oidc: null })
    }
    if (pathname === '/api/auth/login' && method === 'POST') {
      await readJson(req)
      res.setHeader('Set-Cookie', `${authCookie}; Path=/; HttpOnly; SameSite=Lax`)
      return sendJson(res, 200, state.user)
    }
    if (pathname === '/api/auth/logout' && method === 'POST') {
      res.setHeader('Set-Cookie', 'lectern.auth=; Path=/; Max-Age=0; HttpOnly; SameSite=Lax')
      res.setHeader('Clear-Site-Data', '"cache"')
      res.writeHead(204)
      res.end()
      return
    }
    if (!isSignedIn(req)) {
      return sendJson(res, 401, { title: 'Unauthorized' })
    }
    if (pathname === '/api/auth/me' && method === 'GET') {
      return sendJson(res, 200, state.user)
    }
    if (pathname === '/api/tags' && method === 'GET') {
      return sendJson(res, 200, [])
    }
    if (pathname === '/api/imports' && method === 'GET') {
      return sendJson(res, 200, [])
    }
    if (pathname === '/api/settings' && method === 'GET') {
      return sendJson(res, 200, state.settings)
    }
    if (pathname === '/api/settings' && method === 'PUT') {
      state.settings = await readJson(req)
      return sendJson(res, 200, state.settings)
    }
    if (pathname === '/api/articles' && method === 'GET') {
      const view = (searchParams.get('view') ?? 'inbox').toLowerCase()
      const items = state.articles.filter((a) =>
        view === 'archive' ? a.isArchived : view === 'favorites' ? a.isFavorite : !a.isArchived,
      )
      return sendJson(res, 200, { items, nextCursor: null })
    }
    if (pathname === '/api/articles' && method === 'POST') {
      const body = await readJson(req)
      const id = state.nextId++
      const saved = {
        id,
        url: body.url,
        title: `Saved: ${body.url}`,
        siteName: new URL(body.url).hostname,
        excerpt: 'Freshly saved article.',
        leadImageUrl: null,
        readingMinutes: 2,
        savedAt: new Date().toISOString(),
        status: 'Ready',
        failureReason: null,
        isArchived: false,
        isFavorite: false,
        progressPercent: 0,
        tags: [],
      }
      state.articles.unshift(saved)
      state.contents.set(id, {
        html: `<p>Content for ${body.url}</p>`,
        byline: null,
        publishedAt: null,
        wordCount: 120,
        language: 'en',
        canonicalUrl: body.url,
      })
      return sendJson(res, 202, saved)
    }

    const contentMatch = pathname.match(/^\/api\/articles\/(\d+)\/content$/)
    if (contentMatch && method === 'GET') {
      const content = state.contents.get(Number(contentMatch[1]))
      if (!content) return sendJson(res, 404, { title: 'Not found' })
      const serialized = JSON.stringify(content)
      const etag = `"${createHash('sha256').update(serialized).digest('base64url').slice(0, 22)}"`
      if (req.headers['if-none-match'] === etag) {
        res.writeHead(304, { 'Cache-Control': 'private, no-cache', ETag: etag })
        res.end()
        return
      }
      res.writeHead(200, {
        'Content-Type': 'application/json; charset=utf-8',
        'Cache-Control': 'private, no-cache',
        ETag: etag,
      })
      res.end(serialized)
      return
    }

    const highlightsMatch = pathname.match(/^\/api\/articles\/(\d+)\/highlights$/)
    if (highlightsMatch && method === 'GET') {
      return sendJson(res, 200, [])
    }

    const articleMatch = pathname.match(/^\/api\/articles\/(\d+)$/)
    if (articleMatch) {
      const id = Number(articleMatch[1])
      const article = state.articles.find((a) => a.id === id)
      if (!article) return sendJson(res, 404, { title: 'Not found' })
      if (method === 'GET') return sendJson(res, 200, article)
      if (method === 'PATCH') {
        const patch = await readJson(req)
        if (patch.isArchived !== null && patch.isArchived !== undefined) {
          article.isArchived = patch.isArchived
        }
        if (patch.isFavorite !== null && patch.isFavorite !== undefined) {
          article.isFavorite = patch.isFavorite
        }
        if (patch.progressPercent !== null && patch.progressPercent !== undefined) {
          article.progressPercent = patch.progressPercent
        }
        return sendJson(res, 200, article)
      }
      if (method === 'DELETE') {
        state.articles = state.articles.filter((a) => a.id !== id)
        res.writeHead(204)
        res.end()
        return
      }
    }

    return sendJson(res, 404, { title: 'Not found' })
  }

  serveStatic(res, pathname)
})

server.listen(port, '127.0.0.1', () => {
  console.log(`E2E test server listening on http://127.0.0.1:${port}`)
})
