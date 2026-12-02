import type { ReactNode } from 'react'

interface AppShellProps {
  children: ReactNode
  headerEnd?: ReactNode
  /** Site navigation, shown under the header. */
  nav?: ReactNode
}

export function AppShell({ children, headerEnd, nav }: AppShellProps) {
  return (
    <div className="min-h-dvh bg-white text-slate-900">
      <a
        href="#main"
        className="sr-only rounded bg-slate-900 px-4 py-2 text-white focus:not-sr-only focus:absolute focus:top-2 focus:left-2"
      >
        Skip to content
      </a>
      <header className="border-b border-slate-200 px-4 py-3">
        <div className="flex items-center justify-between gap-4">
          <p className="text-lg font-semibold">Lectern</p>
          {headerEnd}
        </div>
        {nav}
      </header>
      <main id="main" tabIndex={-1} className="mx-auto max-w-3xl px-4 py-8 focus:outline-none">
        {children}
      </main>
    </div>
  )
}
