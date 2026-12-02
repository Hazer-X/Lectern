import type { ArticleContent, ArticleSummary } from '../features/articles/api'
import type { Highlight } from '../features/highlights/api'
import { json, type Handler, type RecordedCall } from './fakeApi'
import { signedIn } from './fixtures'

/** The article body and details, as the content endpoint returns them. */
export function content(overrides: Partial<ArticleContent> = {}): ArticleContent {
  return {
    html: '<p>The first paragraph.</p><h1>A section</h1>',
    byline: 'Ada Lovelace',
    publishedAt: '2026-10-03T08:30:00Z',
    wordCount: 900,
    language: 'en',
    canonicalUrl: 'https://example.com/canonical',
    ...overrides,
  }
}

/** A stored highlight on article 1's text ("The first paragraph.A section"): "first" by default. */
export function highlight(id: number, overrides: Partial<Highlight> = {}): Highlight {
  return {
    id,
    articleId: 1,
    quote: 'first',
    prefix: 'The ',
    suffix: ' paragraph.A section',
    startOffset: 4,
    endOffset: 9,
    color: 'Yellow',
    note: null,
    createdAt: '2026-12-01T10:00:00Z',
    ...overrides,
  }
}

/**
 * fakeApi handlers for one article whose summary the test can change, e.g. to finish a fetch while the page polls.
 * PATCH changes the fields that are not null, like the Api. Highlights are kept like the Api keeps them.
 */
export function readerServer(initial: ArticleSummary, initialHighlights: Highlight[] = []) {
  let current = initial
  let highlights = initialHighlights
  const firstNewId = 100
  let nextId = firstNewId
  const idIn = (call: RecordedCall) => Number(call.path.split('/').at(-1))

  const create = (call: RecordedCall) => {
    const created = { ...highlight(nextId++), ...(call.body as object), articleId: initial.id }
    highlights = [...highlights, created]
    return json(201, created)
  }
  // An empty note removes it, like the Api.
  const update = (call: RecordedCall) => {
    const sent = call.body as Pick<Highlight, 'color' | 'note'>
    const changed = {
      ...highlights.find((h) => h.id === idIn(call))!,
      ...sent,
      note: sent.note || null,
    }
    highlights = highlights.map((h) => (h.id === changed.id ? changed : h))
    return json(200, changed)
  }
  const remove = (call: RecordedCall) => {
    highlights = highlights.filter((h) => h.id !== idIn(call))
    return new Response(null, { status: 204 })
  }
  // fakeApi matches whole paths, so each id the test can reach gets its own routes.
  const ids = [...initialHighlights.map((h) => h.id), firstNewId, firstNewId + 1]

  const handlers: Record<string, Handler> = {
    ...signedIn,
    [`GET /api/articles/${initial.id}/highlights`]: () => json(200, highlights),
    [`POST /api/articles/${initial.id}/highlights`]: create,
    ...Object.fromEntries(ids.map((id) => [`PATCH /api/highlights/${id}`, update])),
    ...Object.fromEntries(ids.map((id) => [`DELETE /api/highlights/${id}`, remove])),
    [`GET /api/articles/${initial.id}`]: () => json(200, current),
    [`PATCH /api/articles/${initial.id}`]: (call: RecordedCall) => {
      const sent = Object.entries(call.body as object).filter(([, value]) => value !== null)
      current = { ...current, ...Object.fromEntries(sent) }
      return json(200, current)
    },
    [`GET /api/articles/${initial.id}/content`]: () =>
      current.status === 'Ready' ? json(200, content()) : json(404, { title: 'Not Found' }),
  }
  return { set: (next: ArticleSummary) => (current = next), handlers }
}
