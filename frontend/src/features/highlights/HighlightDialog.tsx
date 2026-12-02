import { useId, useState } from 'react'
import { Dialog } from '../../components/Dialog'
import { ErrorAlert } from '../../components/ErrorAlert'
import { inputClass, primaryButtonClass, secondaryButtonClass } from '../../components/styles'
import {
  highlightColors,
  maxNoteLength,
  useDeleteHighlight,
  useUpdateHighlight,
  type Highlight,
} from './api'

interface HighlightDialogProps {
  articleId: number
  /** The highlight to edit; the dialog is closed while there is none (also once it is deleted). */
  highlight: Highlight | undefined
  onClose: () => void
}

/** Edits one highlight's note and colour, or deletes it. */
export function HighlightDialog({ articleId, highlight, onClose }: HighlightDialogProps) {
  return (
    <Dialog open={highlight !== undefined} onClose={onClose} title="Highlight">
      {highlight && <HighlightForm articleId={articleId} highlight={highlight} onSaved={onClose} />}
    </Dialog>
  )
}

function HighlightForm({
  articleId,
  highlight,
  onSaved,
}: {
  articleId: number
  highlight: Highlight
  onSaved: () => void
}) {
  const [color, setColor] = useState(highlight.color)
  const [note, setNote] = useState(highlight.note ?? '')
  const update = useUpdateHighlight(articleId)
  const remove = useDeleteHighlight(articleId)
  const noteId = useId()
  const colorName = useId()
  const busy = update.isPending || remove.isPending
  const problem = update.error ?? remove.error

  return (
    <form
      onSubmit={(event) => {
        event.preventDefault()
        update.mutate({ id: highlight.id, color, note }, { onSuccess: onSaved })
      }}
      className="flex flex-col gap-4"
    >
      <blockquote className="line-clamp-4 border-l-4 border-line pl-3 whitespace-pre-line italic">
        {highlight.quote}
      </blockquote>
      <div className="flex flex-col gap-1">
        <label htmlFor={noteId} className="font-medium">
          Note
        </label>
        <textarea
          id={noteId}
          value={note}
          onChange={(event) => setNote(event.target.value)}
          maxLength={maxNoteLength}
          rows={4}
          className={inputClass}
        />
      </div>
      <fieldset>
        <legend className="font-medium">Color</legend>
        <div className="mt-1 flex flex-wrap gap-x-4 gap-y-1">
          {highlightColors.map((option) => (
            <label key={option.value} className="flex items-center gap-2">
              <input
                type="radio"
                name={colorName}
                value={option.value}
                checked={option.value === color}
                onChange={() => setColor(option.value)}
                className="size-4 accent-ink"
              />
              <span
                aria-hidden="true"
                className={`size-4 rounded-full border border-control ${option.swatch}`}
              />
              {option.label}
            </label>
          ))}
        </div>
      </fieldset>
      {problem && <ErrorAlert error={problem} />}
      <div className="flex flex-wrap justify-between gap-2">
        <button
          type="button"
          onClick={() => remove.mutate(highlight.id)}
          disabled={busy}
          className={`${secondaryButtonClass} text-danger`}
        >
          Delete highlight
        </button>
        <button type="submit" disabled={busy} className={primaryButtonClass}>
          Save
        </button>
      </div>
    </form>
  )
}
