import type { ReactNode } from 'react'

export function AppShell({ children, headerEnd }: { children: ReactNode; headerEnd?: ReactNode }) {
  return (
    <div className="min-h-dvh bg-white text-slate-900">
      <a
        href="#main"
        className="sr-only rounded bg-slate-900 px-4 py-2 text-white focus:not-sr-only focus:absolute focus:top-2 focus:left-2"
      >
        Skip to content
      </a>
      <header className="flex items-center justify-between gap-4 border-b border-slate-200 px-4 py-3">
        <p className="text-lg font-semibold">Lectern</p>
        {headerEnd}
      </header>
      <main id="main" tabIndex={-1} className="mx-auto max-w-3xl px-4 py-8 focus:outline-none">
        {children}
      </main>
    </div>
  )
}
