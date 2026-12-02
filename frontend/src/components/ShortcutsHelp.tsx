import { Keyboard } from 'lucide-react'
import { useState } from 'react'
import { Dialog } from './Dialog'
import { focusRing } from './styles'
import { useKeyboardShortcuts } from './useKeyboardShortcuts'

const groups: { name: string; keys: [key: string, does: string][] }[] = [
  {
    name: 'Article lists',
    keys: [
      ['j', 'Next article'],
      ['k', 'Previous article'],
      ['Enter', 'Open the article'],
      ['a', 'Archive, or move back to the inbox'],
      ['s', 'Favorite, or remove from favorites'],
      ['/', 'Search'],
    ],
  },
  {
    name: 'Reading an article',
    keys: [
      ['a', 'Archive, or move back to the inbox'],
      ['s', 'Favorite, or remove from favorites'],
      ['h', 'Highlight the selected text'],
      ['Enter', 'Open the highlight that has focus'],
      ['Esc', 'Unselect text, close the reader settings, or go back'],
    ],
  },
  { name: 'Everywhere', keys: [['?', 'Show these shortcuts']] },
]

/** A button (and the "?" key) that lists the keyboard shortcuts. */
export function ShortcutsHelp() {
  const [open, setOpen] = useState(false)
  useKeyboardShortcuts({ '?': () => setOpen(true) })

  return (
    <>
      {/* No keyboard on a phone, so the button only shows on wide screens; "?" works everywhere. */}
      <button
        type="button"
        onClick={() => setOpen(true)}
        aria-keyshortcuts="?"
        className={`hidden items-center gap-3 rounded-md px-2 py-2 text-sm font-medium text-muted hover:bg-line hover:text-ink md:flex ${focusRing}`}
      >
        <Keyboard aria-hidden="true" className="size-5" />
        Keyboard shortcuts
      </button>
      <Dialog open={open} onClose={() => setOpen(false)} title="Keyboard shortcuts">
        <div className="flex flex-col gap-6">
          {groups.map((group) => (
            <section key={group.name} aria-label={group.name}>
              <h3 className="font-semibold">{group.name}</h3>
              <dl className="mt-2 grid grid-cols-[auto_1fr] gap-x-4 gap-y-1">
                {group.keys.map(([key, does]) => (
                  <div key={key} className="contents">
                    <dt>
                      <kbd className="rounded border border-control bg-subtle px-1.5 font-mono text-sm">
                        {key}
                      </kbd>
                    </dt>
                    <dd>{does}</dd>
                  </div>
                ))}
              </dl>
            </section>
          ))}
        </div>
      </Dialog>
    </>
  )
}
