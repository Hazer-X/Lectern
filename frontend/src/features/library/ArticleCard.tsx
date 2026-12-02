import { Link } from 'react-router'
import { ArticleActions } from '../articles/ArticleActions'
import { articleName, isBeingFetched, type ArticleSummary } from '../articles/api'

interface ArticleCardProps {
  article: ArticleSummary
  onArchive: () => void
  onFavorite: () => void
  onDelete: () => void
}

export function ArticleCard({ article, ...actions }: ArticleCardProps) {
  const details = [
    article.siteName,
    article.readingMinutes ? `${article.readingMinutes} min read` : null,
    fetchState(article),
  ].filter(Boolean)

  return (
    <article className="flex flex-col gap-2">
      <h2 className="text-lg font-semibold break-words">
        <Link
          to={`/articles/${article.id}`}
          data-article-link
          className="underline-offset-2 hover:underline"
        >
          {articleName(article)}
        </Link>
      </h2>
      {details.length > 0 && <p className="text-sm text-muted">{details.join(' · ')}</p>}
      {article.excerpt && <p>{article.excerpt}</p>}
      {article.tags.length > 0 && (
        <ul aria-label="Tags" className="flex flex-wrap gap-2">
          {article.tags.map((tag) => (
            <li key={tag.id}>
              <Link
                to={`?tag=${tag.id}`}
                className="rounded bg-subtle px-2 py-0.5 text-sm hover:bg-line"
              >
                {tag.name}
              </Link>
            </li>
          ))}
        </ul>
      )}
      <ArticleActions article={article} {...actions} />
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
