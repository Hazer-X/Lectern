import { errorMessage } from '../api/client'

/** An error from api() (or a message the page already has), announced to screen readers. */
export function ErrorAlert({ error }: { error: unknown }) {
  return (
    <p role="alert" className="rounded border border-danger bg-danger-subtle px-3 py-2 text-danger">
      {errorMessage(error)}
    </p>
  )
}
