import { useId, useRef, useState } from 'react'
import { Link } from 'react-router'
import { isBeingFetched, type ArticleSummary } from '../articles/api'
import { TagEditor } from '../tags/TagEditor'

const actionClass =
  'rounded border border-slate-400 px-3 py-1 text-sm focus:outline-2 focus:outline-offset-2 focus:outline-slate-900'

interface ArticleCardProps {
  article: ArticleSummary
  onArchive: () => void
  onFavorite: () => void
  onDelete: () => void
}

export function ArticleCard({ article, onArchive, onFavorite, onDelete }: ArticleCardProps) {
  const name = article.title ?? article.url
  const editorId = useId()
  const [editingTags, setEditingTags] = useState(false)
  const editTagsButton = useRef<HTMLButtonElement>(null)

  // The editor's own buttons disappear with it, so focus goes back to the button that opened it.
  const closeTagEditor = () => {
    setEditingTags(false)
    editTagsButton.current?.focus()
  }
  const details = [
    article.siteName,
    article.readingMinutes ? `${article.readingMinutes} min read` : null,
    fetchState(article),
  ].filter(Boolean)

  return (
    <article className="flex flex-col gap-2">
      <h2 className="text-lg font-semibold break-words">
        <a
          href={article.url}
          target="_blank"
          rel="noopener noreferrer"
          className="underline-offset-2 hover:underline"
        >
          {name}
        </a>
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
      <div className="flex flex-wrap gap-2">
        <button
          type="button"
          onClick={onArchive}
          aria-label={`${article.isArchived ? 'Move to inbox' : 'Archive'} “${name}”`}
          className={actionClass}
        >
          {article.isArchived ? 'Move to inbox' : 'Archive'}
        </button>
        <button
          type="button"
          onClick={onFavorite}
          aria-pressed={article.isFavorite}
          aria-label={`Favorite “${name}”`}
          className={actionClass}
        >
          {article.isFavorite ? '★ Favorite' : '☆ Favorite'}
        </button>
        <button
          ref={editTagsButton}
          type="button"
          onClick={() => setEditingTags((open) => !open)}
          aria-expanded={editingTags}
          aria-controls={editorId}
          aria-label={`Edit tags of “${name}”`}
          className={actionClass}
        >
          Edit tags
        </button>
        <button
          type="button"
          onClick={onDelete}
          aria-label={`Delete “${name}”`}
          className={actionClass}
        >
          Delete
        </button>
      </div>
      {editingTags && (
        <div id={editorId}>
          <TagEditor article={article} onDone={closeTagEditor} />
        </div>
      )}
    </article>
  )
}

function fetchState(article: ArticleSummary): string | null {
  if (isBeingFetched(article)) return 'Fetching…'
  if (article.status === 'Failed') return `Could not fetch: ${article.failureReason}`
  if (article.status === 'Pending') return `Will try again: ${article.failureReason}`
  return null
}
