import type { ArticleSummary } from '../features/articles/api'
import { json } from './fakeApi'

/** fakeApi handlers for a signed-in user. */
export const signedIn = {
  'GET /api/auth/me': () => json(200, { id: '1', userName: 'alice', isAdmin: true }),
}

/** A fetched, unread article "Post {id}" at https://example.com/{id}. */
export function article(id: number, overrides: Partial<ArticleSummary> = {}): ArticleSummary {
  return {
    id,
    url: `https://example.com/${id}`,
    status: 'Ready',
    failureReason: null,
    title: `Post ${id}`,
    siteName: 'Example',
    excerpt: null,
    leadImageUrl: null,
    readingMinutes: 4,
    savedAt: '2026-12-01T10:00:00Z',
    isArchived: false,
    isFavorite: false,
    progressPercent: 0,
    tags: [],
    ...overrides,
  }
}
