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
        <Link to={`/articles/${article.id}`} className="underline-offset-2 hover:underline">
          {articleName(article)}
        </Link>
      </h2>
      {details.length > 0 && <p className="text-sm text-slate-700">{details.join(' · ')}</p>}
      {article.excerpt && <p className="text-slate-800">{article.excerpt}</p>}
      {article.tags.length > 0 && (
        <ul aria-label="Tags" className="flex flex-wrap gap-2">
          {article.tags.map((tag) => (
            <li key={tag.id}>
              <Link
                to={`?tag=${tag.id}`}
                className="rounded bg-slate-100 px-2 py-0.5 text-sm text-slate-800 hover:bg-slate-200"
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
