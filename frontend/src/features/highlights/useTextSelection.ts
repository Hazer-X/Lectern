import { useCallback, useEffect, useRef, useState, type RefObject } from 'react'
import { offsetsOf, trimSpan, type TextSpan } from './textOffsets'

export interface TextSelection extends TextSpan {
  /** Where the toolbar goes, in page coordinates: centred just below the selection. */
  top: number
  left: number
}

/** Keeps the toolbar's centre this far from the window's edges, so all of it stays on screen. */
const toolbarHalfWidth = 120

/**
 * The text selected inside `root`, without whitespace at its ends. A press on `keep` (the toolbar) doesn't end it:
 * phones clear the selection on the very tap that should act on it. `clear` ends it once the toolbar is done.
 */
export function useTextSelection(
  root: RefObject<HTMLElement | null>,
  keep: RefObject<HTMLElement | null>,
): { selection: TextSelection | null; clear: () => void } {
  const [selection, setSelection] = useState<TextSelection | null>(null)
  const pressingKeep = useRef(false)

  useEffect(() => {
    const onPointerDown = (event: PointerEvent) => {
      pressingKeep.current = event.target instanceof Node && !!keep.current?.contains(event.target)
    }
    const onSelectionChange = () => {
      const current = document.getSelection()
      const element = root.current
      if (!element || !current || current.rangeCount === 0 || current.isCollapsed) {
        if (!pressingKeep.current) setSelection(null)
        return
      }
      const range = current.getRangeAt(0)
      const span = offsetsOf(element, range)
      const trimmed = span && trimSpan(element.textContent ?? '', span)
      setSelection(trimmed && { ...trimmed, ...placeBelow(range) })
    }
    document.addEventListener('pointerdown', onPointerDown, true)
    document.addEventListener('selectionchange', onSelectionChange)
    return () => {
      document.removeEventListener('pointerdown', onPointerDown, true)
      document.removeEventListener('selectionchange', onSelectionChange)
    }
  }, [root, keep])

  const clear = useCallback(() => {
    pressingKeep.current = false
    setSelection(null)
  }, [])
  return { selection, clear }
}

function placeBelow(range: Range): Pick<TextSelection, 'top' | 'left'> {
  const rect = range.getBoundingClientRect()
  const width = document.documentElement.clientWidth
  const centre = Math.max(
    toolbarHalfWidth,
    Math.min(rect.left + rect.width / 2, width - toolbarHalfWidth),
  )
  return { top: rect.bottom + window.scrollY + 8, left: centre + window.scrollX }
}

/** Removes the page's text selection; false when there was none. */
export function dismissSelection(): boolean {
  const selection = document.getSelection()
  if (!selection || selection.isCollapsed) return false
  selection.removeAllRanges()
  return true
}
