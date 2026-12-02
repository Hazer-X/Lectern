import { fireEvent, render } from '@testing-library/react'
import type { ReactNode } from 'react'
import { describe, expect, test, vi } from 'vitest'
import { useKeyboardShortcuts, type Shortcuts } from './useKeyboardShortcuts'

function Page({ shortcuts, children }: { shortcuts: Shortcuts; children?: ReactNode }) {
  useKeyboardShortcuts(shortcuts)
  return <>{children}</>
}

/** Presses `key` on `target` (the page by default); true when the shortcut took the key. */
const press = (key: string, target: Element = document.body, init: KeyboardEventInit = {}) =>
  !fireEvent.keyDown(target, { key, ...init })

describe('useKeyboardShortcuts', () => {
  test('runs the action for its key and keeps the key from doing anything else', () => {
    const next = vi.fn()
    render(<Page shortcuts={{ j: next }} />)

    expect(press('j')).toBe(true)
    expect(next).toHaveBeenCalledOnce()
  })

  test('leaves other keys alone', () => {
    const next = vi.fn()
    render(<Page shortcuts={{ j: next }} />)

    expect(press('x')).toBe(false)
    expect(press('J')).toBe(false)
    expect(next).not.toHaveBeenCalled()
  })

  test.each([
    ['a text field', <input key="i" aria-label="field" />],
    ['a search field', <input key="i" type="search" aria-label="field" />],
    ['a text area', <textarea key="i" aria-label="field" />],
    ['a select', <select key="i" aria-label="field" />],
    [
      'editable text',
      <div key="i" aria-label="field" contentEditable suppressContentEditableWarning />,
    ],
  ])('ignores keys typed into %s', (_name, field) => {
    const next = vi.fn()
    const { getByLabelText } = render(<Page shortcuts={{ j: next }}>{field}</Page>)

    expect(press('j', getByLabelText('field'))).toBe(false)
    expect(next).not.toHaveBeenCalled()
  })

  test.each(['checkbox', 'radio', 'range', 'button'])(
    'works while a %s has focus, as it takes no letters',
    (type) => {
      const next = vi.fn()
      const { getByLabelText } = render(
        <Page shortcuts={{ j: next }}>
          <input type={type} aria-label="control" />
        </Page>,
      )

      expect(press('j', getByLabelText('control'))).toBe(true)
      expect(next).toHaveBeenCalledOnce()
    },
  )

  test.each(['ctrlKey', 'altKey', 'metaKey'])(
    'leaves the key to the browser with %s',
    (modifier) => {
      const search = vi.fn()
      render(<Page shortcuts={{ '/': search }} />)

      expect(press('/', document.body, { [modifier]: true })).toBe(false)
      expect(search).not.toHaveBeenCalled()
    },
  )

  test('leaves keys inside a dialog to the dialog', () => {
    const back = vi.fn()
    const { getByRole } = render(
      <Page shortcuts={{ Escape: back }}>
        <dialog open>
          <button type="button">Close</button>
        </dialog>
      </Page>,
    )

    expect(press('Escape', getByRole('button', { name: 'Close' }))).toBe(false)
    expect(back).not.toHaveBeenCalled()
  })

  test('uses the actions from the latest render, and stops when unmounted', () => {
    const first = vi.fn()
    const second = vi.fn()
    const { rerender, unmount } = render(<Page shortcuts={{ j: first }} />)

    rerender(<Page shortcuts={{ j: second }} />)
    press('j')
    unmount()
    press('j')

    expect(first).not.toHaveBeenCalled()
    expect(second).toHaveBeenCalledOnce()
  })
})
