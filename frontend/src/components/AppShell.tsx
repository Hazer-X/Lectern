import type { ReactNode } from 'react'
import { Logo } from './Logo'
import { SkipLink } from './SkipLink'

/** The frame for pages without the app's navigation: sign-in, registration, loading and crash pages. */
export function AppShell({ children }: { children: ReactNode }) {
  return (
    <div className="min-h-dvh">
      <SkipLink />
      <header className="flex items-center gap-2 px-4 py-4 text-lg font-semibold md:px-10">
        <Logo />
        Lectern
      </header>
      <main id="main" tabIndex={-1} className="mx-auto max-w-md px-4 py-8 focus:outline-none">
        {children}
      </main>
    </div>
  )
}
