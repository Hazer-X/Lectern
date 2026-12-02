import { useEffect, useEffectEvent } from 'react'

/** Actions by `KeyboardEvent.key`, e.g. `{ j: next, '?': showHelp, Escape: close }`. */
export type Shortcuts = Partial<Record<string, () => void>>

// Inputs where a letter key types nothing, so a shortcut can't swallow text.
const nonTextInputs = new Set([
  'checkbox',
  'radio',
  'range',
  'button',
  'submit',
  'reset',
  'color',
  'file',
])

/** True when the key goes into text the user is writing. */
function isTyping(target: EventTarget | null): boolean {
  if (!(target instanceof HTMLElement)) return false
  if (target.closest('[contenteditable]:not([contenteditable="false"])')) return true
  if (target instanceof HTMLTextAreaElement || target instanceof HTMLSelectElement) return true
  return target instanceof HTMLInputElement && !nonTextInputs.has(target.type)
}

/**
 * Single-key shortcuts for the whole page. Keys are left alone while the user types, while a dialog has focus (it
 * handles its own keys), and with Ctrl, Alt or Meta held (browser and system shortcuts).
 */
export function useKeyboardShortcuts(shortcuts: Shortcuts): void {
  const onKeyDown = useEffectEvent((event: KeyboardEvent) => {
    if (event.defaultPrevented || event.ctrlKey || event.altKey || event.metaKey) return
    if (isTyping(event.target)) return
    if (event.target instanceof Element && event.target.closest('dialog')) return
    const action = shortcuts[event.key]
    if (!action) return
    // Stops the key from also doing its default, e.g. "/" opening the browser's quick find or typing into a field.
    event.preventDefault()
    action()
  })

  useEffect(() => {
    const listener = (event: KeyboardEvent) => onKeyDown(event)
    document.addEventListener('keydown', listener)
    return () => document.removeEventListener('keydown', listener)
  }, [])
}
