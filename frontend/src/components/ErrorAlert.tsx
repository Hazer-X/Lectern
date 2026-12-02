import { errorMessage } from '../api/client'

/** An error from api() (or a message the page already has), announced to screen readers. */
export function ErrorAlert({ error }: { error: unknown }) {
  return (
    <p role="alert" className="rounded border border-red-700 bg-red-50 px-3 py-2 text-red-800">
      {errorMessage(error)}
    </p>
  )
}
