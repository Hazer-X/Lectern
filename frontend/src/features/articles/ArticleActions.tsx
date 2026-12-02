import { Archive, ArchiveRestore, Star, Tag, Trash2 } from 'lucide-react'
import { useId, useRef, useState } from 'react'
import { IconButton } from '../../components/IconButton'
import { TagEditor } from '../tags/TagEditor'
import { articleName, type ArticleSummary } from './api'

interface ArticleActionsProps {
  article: ArticleSummary
  onArchive: () => void
  onFavorite: () => void
  onDelete: () => void
}

/**
 * Archive, favorite, tag and delete buttons for one article, as icons. Labels name the article, as lists show many.
 * The tag editor opens in a panel below the buttons.
 */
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
    <div className="relative">
      <div className="flex items-center gap-0.5">
        <IconButton
          onClick={onArchive}
          icon={article.isArchived ? ArchiveRestore : Archive}
          label={`${article.isArchived ? 'Move to inbox' : 'Archive'} “${name}”`}
          tooltip={article.isArchived ? 'Move to inbox' : 'Archive'}
        />
        <IconButton
          onClick={onFavorite}
          icon={Star}
          aria-pressed={article.isFavorite}
          label={`Favorite “${name}”`}
          tooltip={article.isFavorite ? 'Remove from favorites' : 'Favorite'}
        />
        <IconButton
          ref={editTagsButton}
          onClick={() => setEditingTags((open) => !open)}
          icon={Tag}
          aria-expanded={editingTags}
          aria-controls={editorId}
          label={`Edit tags of “${name}”`}
          tooltip="Edit tags"
        />
        <IconButton onClick={onDelete} icon={Trash2} label={`Delete “${name}”`} tooltip="Delete" />
      </div>
      {editingTags && (
        <div
          id={editorId}
          className="absolute top-full right-0 z-20 mt-2 w-80 max-w-[calc(100vw-2rem)] rounded-lg border border-line bg-page p-4 shadow-lg"
        >
          <TagEditor article={article} onDone={closeTagEditor} />
        </div>
      )}
    </div>
  )
}
