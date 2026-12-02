import { NotebookPen } from 'lucide-react'
import { useRef, type RefObject } from 'react'
import { createPortal } from 'react-dom'
import { ErrorAlert } from '../../components/ErrorAlert'
import { IconButton } from '../../components/IconButton'
import { focusRing } from '../../components/styles'
import { useKeyboardShortcuts } from '../../components/useKeyboardShortcuts'
import { highlightColors, useCreateHighlight, type Highlight, type HighlightColor } from './api'
import { anchorOf } from './textOffsets'
import { dismissSelection, useTextSelection } from './useTextSelection'

interface SelectionToolbarProps {
  articleId: number
  /** The article text; only selections inside it can be highlighted. */
  root: RefObject<HTMLElement | null>
  /** After "Highlight and add a note" has created the highlight. */
  onAddNote: (highlightId: number) => void
}

/**
 * Buttons under the selected article text that highlight it in a colour, or highlight it and open the note. The h key
 * highlights the selection in yellow, so it works without a mouse.
 */
export function SelectionToolbar({ articleId, root, onAddNote }: SelectionToolbarProps) {
  const toolbar = useRef<HTMLFieldSetElement>(null)
  const { selection, clear } = useTextSelection(root, toolbar)
  const create = useCreateHighlight(articleId)

  const highlight = (color: HighlightColor, then?: (created: Highlight) => void) => {
    if (!selection || !root.current || create.isPending) return
    const anchor = anchorOf(root.current.textContent ?? '', selection)
    create.mutate(
      { anchor, color },
      {
        onSuccess: (created) => {
          dismissSelection()
          clear()
          then?.(created)
        },
      },
    )
  }
  useKeyboardShortcuts(selection ? { h: () => highlight('Yellow') } : {})

  if (!selection) return null
  // In <body>, so it can sit at page coordinates; it is not part of the article's text either way.
  return createPortal(
    <fieldset
      ref={toolbar}
      style={{ top: selection.top, left: selection.left }}
      className="absolute z-30 flex max-w-72 -translate-x-1/2 flex-col gap-1 rounded-lg border border-line bg-page p-1 shadow-lg"
    >
      <legend className="sr-only">Highlight the selected text</legend>
      <div className="flex items-center gap-0.5">
        {highlightColors.map(({ value, label, swatch }) => (
          <button
            key={value}
            type="button"
            onClick={() => highlight(value)}
            disabled={create.isPending}
            aria-label={`Highlight in ${label.toLowerCase()}`}
            aria-keyshortcuts={value === 'Yellow' ? 'h' : undefined}
            title={`Highlight in ${label.toLowerCase()}`}
            className={`size-9 rounded-md p-2 hover:bg-subtle disabled:opacity-60 ${focusRing}`}
          >
            <span className={`block size-full rounded-full border border-control ${swatch}`} />
          </button>
        ))}
        <IconButton
          onClick={() => highlight('Yellow', (created) => onAddNote(created.id))}
          disabled={create.isPending}
          icon={NotebookPen}
          label="Highlight and add a note"
        />
      </div>
      {create.isError && <ErrorAlert error={create.error} />}
    </fieldset>,
    document.body,
  )
}
