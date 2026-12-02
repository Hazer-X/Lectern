import { useId, useRef, useState } from 'react'
import { TagEditor } from '../tags/TagEditor'
import { articleName, type ArticleSummary } from './api'

const actionClass =
  'rounded border border-slate-400 px-3 py-1 text-sm focus:outline-2 focus:outline-offset-2 focus:outline-slate-900'

interface ArticleActionsProps {
  article: ArticleSummary
  onArchive: () => void
  onFavorite: () => void
  onDelete: () => void
}

/** Archive, favorite, tag and delete buttons for one article. Labels name the article, as lists show many. */
export function ArticleActions({ article, onArchive, onFavorite, onDelete }: ArticleActionsProps) {
  const name = articleName(article)
  const editorId = useId()
  const [editingTags, setEditingTags] = useState(false)
  const editTagsButton = useRef<HTMLButtonElement>(null)

  // The editor's own buttons disappear with it, so focus goes back to the button that opened it.
  const closeTagEditor = () => {
    setEditingTags(false)
    editTagsButton.current?.focus()
  }

  return (
    <>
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
    </>
  )
}
