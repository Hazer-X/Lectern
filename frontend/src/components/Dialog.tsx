import { X } from 'lucide-react'
import { useEffect, useId, useRef, type ReactNode } from 'react'
import { IconButton } from './IconButton'

interface DialogProps {
  open: boolean
  /** Runs however the dialog closes: Esc, the Close button or the browser. */
  onClose: () => void
  title: string
  /** Rendered only while open, so every opening starts fresh. Its first form field gets focus. */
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
    if (open && !element.open) {
      element.showModal()
      // Browsers differ on what showModal focuses; a form's first field is where the user wants to start.
      element.querySelector<HTMLElement>('input, select, textarea')?.focus()
    }
    if (!open && element.open) element.close()
  }, [open])

  return (
    <dialog
      ref={dialog}
      aria-labelledby={titleId}
      onClose={onClose}
      className="m-auto w-[calc(100%-2rem)] max-w-lg rounded-lg border border-line bg-page p-6 text-ink shadow-xl backdrop:bg-black/50"
    >
      <div className="flex items-start justify-between gap-4">
        <h2 id={titleId} className="text-xl font-semibold">
          {title}
        </h2>
        <IconButton
          onClick={() => dialog.current?.close()}
          icon={X}
          label="Close"
          className="-mt-1 -mr-2"
        />
      </div>
      <div className="mt-4">{open && children}</div>
    </dialog>
  )
}
