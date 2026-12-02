import { useEffect } from 'react'
import { isRouteErrorResponse, useRouteError } from 'react-router'
import { AppShell } from './AppShell'
import { NotFoundPage } from './NotFoundPage'
import { secondaryButtonClass } from './styles'

/** Shown instead of a page that crashed while rendering. Details stay in the console, not on screen. */
export function RouteError() {
  const error = useRouteError()
  useEffect(() => console.error(error), [error])

  return (
    <AppShell>
      {isRouteErrorResponse(error) && error.status === 404 ? (
        <NotFoundPage />
      ) : (
        <>
          <h1 className="text-2xl font-semibold">Something went wrong</h1>
          <p role="alert" className="mt-2 text-slate-700">
            This page hit an unexpected error. Reloading usually helps.
          </p>
          <button
            type="button"
            onClick={() => window.location.reload()}
            className={`mt-4 ${secondaryButtonClass}`}
          >
            Reload the page
          </button>
        </>
      )}
    </AppShell>
  )
}
