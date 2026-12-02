import { fireEvent } from '@testing-library/react'

/** Presses `key` where the focus is, like a keyboard does. False when a shortcut took the key. */
export const press = (key: string) =>
  fireEvent.keyDown(document.activeElement ?? document.body, { key })
