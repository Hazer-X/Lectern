import { useEffect, useEffectEvent, type RefObject } from 'react'

/**
 * Opens a highlight when its text is clicked, or on Enter while it has focus (after "Go to"). Links inside a
 * highlight still just open.
 */
export function useMarkActivation(
  root: RefObject<HTMLElement | null>,
  onActivate: (highlightId: number) => void,
): void {
  const activate = useEffectEvent(onActivate)

  useEffect(() => {
    const element = root.current
    if (!element) return
    const onClick = (event: MouseEvent) => {
      const mark = markAt(event.target)
      // Selecting text with the mouse ends in a click too; that selection is for a new highlight.
      if (mark && document.getSelection()?.isCollapsed !== false) activate(idOf(mark))
    }
    const onKeyDown = (event: KeyboardEvent) => {
      const mark = event.key === 'Enter' ? markAt(event.target) : null
      if (!mark) return
      event.preventDefault()
      activate(idOf(mark))
    }
    element.addEventListener('click', onClick)
    element.addEventListener('keydown', onKeyDown)
    return () => {
      element.removeEventListener('click', onClick)
      element.removeEventListener('keydown', onKeyDown)
    }
  }, [root])
}

function markAt(target: EventTarget | null): HTMLElement | null {
  if (!(target instanceof Element) || target.closest('a')) return null
  return target.closest<HTMLElement>('mark[data-highlight-id]')
}

const idOf = (mark: HTMLElement) => Number(mark.dataset.highlightId)

/** Scrolls the highlight's text into view and gives it focus; false when it isn't in the text. */
export function focusMark(highlightId: number): boolean {
  const mark = document.querySelector<HTMLElement>(`mark[data-highlight-id="${highlightId}"]`)
  if (!mark) return false
  mark.scrollIntoView({ block: 'center' })
  mark.focus({ preventScroll: true })
  return true
}
