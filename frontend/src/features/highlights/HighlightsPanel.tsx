import { Highlighter } from 'lucide-react'
import { useId, useRef, useState } from 'react'
import { Dialog } from '../../components/Dialog'
import { ErrorAlert } from '../../components/ErrorAlert'
import { iconButtonClass, secondaryButtonClass } from '../../components/styles'
import type { TextMark } from '../reader/renderArticle'
import { highlightColors, type Highlight, type useHighlights } from './api'
import { focusMark } from './useMarkActivation'

const borderOf = Object.fromEntries(highlightColors.map(({ value, border }) => [value, border]))

interface HighlightsPanelProps {
  highlights: ReturnType<typeof useHighlights>
  /** The highlights found in the text; the others can't be gone to. */
  marks: TextMark[]
  onEdit: (highlightId: number) => void
}

/**
 * A toolbar button that lists the article's highlights and notes, so they can be read, found in the text and edited
 * without a mouse.
 */
export function HighlightsPanel({ highlights, marks, onEdit }: HighlightsPanelProps) {
  const [open, setOpen] = useState(false)
  // Focus moves to the highlight once the list has closed and the browser has put focus back on the button.
  const goTo = useRef<number | null>(null)
  const count = highlights.data?.length ?? 0

  const onClosed = () => {
    setOpen(false)
    if (goTo.current !== null) focusMark(goTo.current)
    goTo.current = null
  }

  return (
    <>
      <button
        type="button"
        onClick={() => setOpen(true)}
        disabled={highlights.isPending}
        title="Highlights"
        className={`${iconButtonClass} w-auto px-2 ${count > 0 ? 'gap-1' : ''}`}
      >
        <Highlighter aria-hidden="true" className="size-5" />
        <span className="text-sm font-medium">
          <span className="sr-only">Highlights (</span>
          {count > 0 ? count : <span className="sr-only">0</span>}
          <span className="sr-only">)</span>
        </span>
      </button>
      <Dialog open={open} onClose={onClosed} title="Highlights">
        {highlights.isError ? (
          <ErrorAlert error={highlights.error} />
        ) : count === 0 ? (
          <p className="text-muted">
            No highlights yet. Select text in the article to highlight it.
          </p>
        ) : (
          <ol className="flex flex-col gap-5">
            {highlights.data?.map((highlight) => (
              <HighlightItem
                key={highlight.id}
                highlight={highlight}
                inText={marks.some((mark) => mark.id === highlight.id)}
                onGoTo={() => {
                  goTo.current = highlight.id
                  setOpen(false)
                }}
                onEdit={() => {
                  setOpen(false)
                  onEdit(highlight.id)
                }}
              />
            ))}
          </ol>
        )}
      </Dialog>
    </>
  )
}

interface HighlightItemProps {
  highlight: Highlight
  /** False when the quote can't be found in the article's text any more. */
  inText: boolean
  onGoTo: () => void
  onEdit: () => void
}

function HighlightItem({ highlight, inText, onGoTo, onEdit }: HighlightItemProps) {
  const quoteId = useId()
  return (
    <li className={`flex flex-col gap-2 border-l-4 pl-3 ${borderOf[highlight.color]}`}>
      <blockquote id={quoteId} className="line-clamp-4 whitespace-pre-line italic">
        {highlight.quote}
      </blockquote>
      {highlight.note && <p className="whitespace-pre-line text-muted">{highlight.note}</p>}
      {!inText && (
        <p className="text-sm text-muted">This passage is no longer in the article's text.</p>
      )}
      <div className="flex gap-2">
        {inText && (
          <button
            type="button"
            onClick={onGoTo}
            aria-describedby={quoteId}
            className={`${secondaryButtonClass} px-3 py-1 text-sm`}
          >
            Go to
          </button>
        )}
        <button
          type="button"
          onClick={onEdit}
          aria-describedby={quoteId}
          className={`${secondaryButtonClass} px-3 py-1 text-sm`}
        >
          Edit
        </button>
      </div>
    </li>
  )
}
