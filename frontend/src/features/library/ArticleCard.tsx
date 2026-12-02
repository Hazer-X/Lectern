import { Star } from 'lucide-react'
import { Link } from 'react-router'
import { focusRing } from '../../components/styles'
import { ArticleActions } from '../articles/ArticleActions'
import { articleName, isBeingFetched, type ArticleSummary } from '../articles/api'

interface ArticleCardProps {
  article: ArticleSummary
  onArchive: () => void
  onFavorite: () => void
  onDelete: () => void
}

/**
 * One row of the library. On devices with a mouse the actions appear on hover or keyboard focus, so the list stays
 * calm; touch screens always show them.
 */
export function ArticleCard({ article, ...actions }: ArticleCardProps) {
  const details = [
    article.siteName,
    article.readingMinutes ? `${article.readingMinutes} min read` : null,
    fetchState(article),
  ].filter(Boolean)

  return (
    <article className="group flex flex-col gap-2 sm:flex-row sm:items-start sm:gap-4">
      <div className="min-w-0 flex-1">
        <h2 className="leading-snug font-semibold break-words">
          <Link
            to={`/articles/${article.id}`}
            data-article-link
            className={`rounded-sm hover:text-accent ${focusRing}`}
          >
            {articleName(article)}
          </Link>
          {/* The favorite button says so to screen readers; this is the always-visible hint. */}
          {article.isFavorite && (
            <Star
              aria-hidden="true"
              className="ml-1.5 inline size-4 fill-current align-[-2px] text-accent"
            />
          )}
        </h2>
        {details.length > 0 && <p className="mt-1 text-sm text-muted">{details.join(' · ')}</p>}
        {article.excerpt && (
          <p className="mt-1 line-clamp-2 text-sm text-muted">{article.excerpt}</p>
        )}
        {article.tags.length > 0 && (
          <ul aria-label="Tags" className="mt-2 flex flex-wrap gap-1.5">
            {article.tags.map((tag) => (
              <li key={tag.id}>
                <Link
                  to={`?tag=${tag.id}`}
                  className={`rounded-full bg-subtle px-2.5 py-0.5 text-xs font-medium hover:bg-accent-subtle ${focusRing}`}
                >
                  {tag.name}
                </Link>
              </li>
            ))}
          </ul>
        )}
      </div>
      <div className="shrink-0 [@media(hover:hover)]:opacity-0 [@media(hover:hover)]:group-focus-within:opacity-100 [@media(hover:hover)]:group-hover:opacity-100">
        <ArticleActions article={article} {...actions} />
      </div>
    </article>
  )
}

/** A line about fetching, or null once the article is ready. */
function fetchState(article: ArticleSummary): string | null {
  if (isBeingFetched(article)) return 'Fetching…'
  if (article.status === 'Failed') return `Could not fetch: ${article.failureReason}`
  if (article.status === 'Pending') return `Will try again: ${article.failureReason}`
  return null
}
