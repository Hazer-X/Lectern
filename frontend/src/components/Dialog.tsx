import { useEffect, useId, useRef, type ReactNode } from 'react'
import { smallButtonClass } from './styles'

interface DialogProps {
  open: boolean
  /** Runs however the dialog closes: Esc, the Close button or the browser. */
  onClose: () => void
  title: string
  children: ReactNode
}

/**
 * A modal dialog on the native <dialog>: the browser keeps focus inside it, closes it on Esc and returns focus to
 * where it was.
 */
export function Dialog({ open, onClose, title, children }: DialogProps) {
  const dialog = useRef<HTMLDialogElement>(null)
  const titleId = useId()

  useEffect(() => {
    const element = dialog.current
    if (!element) return
    if (open && !element.open) element.showModal()
    if (!open && element.open) element.close()
  }, [open])

  return (
    <dialog
      ref={dialog}
      aria-labelledby={titleId}
      onClose={onClose}
      className="m-auto w-full max-w-lg rounded border border-line bg-page p-6 text-ink backdrop:bg-black/50"
    >
      <div className="flex items-start justify-between gap-4">
        <h2 id={titleId} className="text-xl font-semibold">
          {title}
        </h2>
        <button type="button" onClick={() => dialog.current?.close()} className={smallButtonClass}>
          Close
        </button>
      </div>
      <div className="mt-4">{children}</div>
    </dialog>
  )
}
