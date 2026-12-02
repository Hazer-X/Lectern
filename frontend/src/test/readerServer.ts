import type { ArticleContent, ArticleSummary } from '../features/articles/api'
import { json, type RecordedCall } from './fakeApi'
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

/**
 * fakeApi handlers for one article whose summary the test can change, e.g. to finish a fetch while the page polls.
 * PATCH changes the fields that are not null, like the Api.
 */
export function readerServer(initial: ArticleSummary) {
  let current = initial
  return {
    set: (next: ArticleSummary) => (current = next),
    handlers: {
      ...signedIn,
      [`GET /api/articles/${initial.id}`]: () => json(200, current),
      [`PATCH /api/articles/${initial.id}`]: (call: RecordedCall) => {
        const sent = Object.entries(call.body as object).filter(([, value]) => value !== null)
        current = { ...current, ...Object.fromEntries(sent) }
        return json(200, current)
      },
      [`GET /api/articles/${initial.id}/content`]: () =>
        current.status === 'Ready' ? json(200, content()) : json(404, { title: 'Not Found' }),
    },
  }
}
