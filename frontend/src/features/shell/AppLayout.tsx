import { Archive, Inbox, LogOut, Plus, Settings, Star, Tags, type LucideIcon } from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { Link, NavLink, useNavigate } from 'react-router'
import { errorMessage } from '../../api/client'
import { Dialog } from '../../components/Dialog'
import { IconButton } from '../../components/IconButton'
import { Logo } from '../../components/Logo'
import { ShortcutsHelp } from '../../components/ShortcutsHelp'
import { SkipLink } from '../../components/SkipLink'
import { focusRing } from '../../components/styles'
import { useLogout, type User } from '../auth/api'
import { SaveLinkForm } from '../save/SaveLinkForm'
import { InstallButton } from '../../pwa/InstallButton'
import { OfflineBanner } from '../../pwa/OfflineBanner'

const navLinks: { to: string; label: string; icon: LucideIcon }[] = [
  { to: '/', label: 'Inbox', icon: Inbox },
  { to: '/archive', label: 'Archive', icon: Archive },
  { to: '/favorites', label: 'Favorites', icon: Star },
  { to: '/tags', label: 'Tags', icon: Tags },
  { to: '/settings', label: 'Settings', icon: Settings },
]

/**
 * The signed-in frame. One set of elements, laid out two ways: on wide screens a sidebar (logo, Save link, nav,
 * account); on phones the logo and account form a top bar, the nav a bottom tab bar and Save link a floating
 * button. The sidebar wrapper is `display: contents` on phones so its children join the page grid.
 */
export function AppLayout({ user, children }: { user: User; children: ReactNode }) {
  return (
    <div className="grid min-h-dvh grid-cols-[1fr_auto] grid-rows-[auto_1fr_auto] [grid-template-areas:'brand_account'_'main_main'_'nav_nav'] md:flex">
      <SkipLink />
      <header className="contents md:sticky md:top-0 md:flex md:h-dvh md:w-60 md:shrink-0 md:flex-col md:gap-6 md:border-r md:border-line md:bg-subtle md:px-3 md:py-5">
        <Link
          to="/"
          className="flex items-center gap-2 border-b border-line px-4 py-3 text-lg font-semibold [grid-area:brand] md:border-0 md:px-2 md:py-0"
        >
          <Logo />
          Lectern
        </Link>
        <SaveLinkButton />
        <MainNav />
        <Account user={user} />
      </header>
      <main
        id="main"
        tabIndex={-1}
        className="min-w-0 flex-1 px-4 pt-6 pb-24 [grid-area:main] focus:outline-none md:px-10 md:py-10"
      >
        <div className="mx-auto max-w-3xl">
          <OfflineBanner />
          {children}
        </div>
      </main>
    </div>
  )
}

/** NavLink marks the current page with aria-current="page". */
function MainNav() {
  return (
    <nav
      aria-label="Main"
      className="sticky bottom-0 border-t border-line bg-page pb-[env(safe-area-inset-bottom)] [grid-area:nav] md:static md:flex-1 md:border-0 md:bg-transparent md:pb-0"
    >
      <ul className="grid grid-cols-5 md:flex md:flex-col md:gap-1">
        {navLinks.map(({ to, label, icon: Icon }) => (
          <li key={to}>
            <NavLink
              to={to}
              end
              className={`flex flex-col items-center gap-1 py-2 text-xs font-medium text-muted hover:text-ink aria-[current=page]:text-accent md:flex-row md:gap-3 md:rounded-md md:px-2 md:text-sm md:hover:bg-line md:aria-[current=page]:bg-accent-subtle ${focusRing}`}
            >
              <Icon aria-hidden="true" className="size-5" />
              {label}
            </NavLink>
          </li>
        ))}
      </ul>
    </nav>
  )
}

/** Opens the save form in a dialog. A floating round button on phones, a full-width button in the sidebar. */
function SaveLinkButton() {
  const [open, setOpen] = useState(false)
  return (
    <>
      <button
        type="button"
        onClick={() => setOpen(true)}
        className={`fixed right-4 bottom-[calc(4.75rem+env(safe-area-inset-bottom))] z-10 inline-flex size-14 items-center justify-center gap-2 rounded-full bg-accent font-medium text-on-accent shadow-lg hover:opacity-90 md:static md:h-auto md:w-full md:rounded-md md:px-4 md:py-2 md:shadow-none ${focusRing}`}
      >
        <Plus aria-hidden="true" className="size-6 md:size-5" />
        <span className="sr-only md:not-sr-only">Save link</span>
      </button>
      <Dialog open={open} onClose={() => setOpen(false)} title="Save a link">
        <div className="flex flex-col gap-4">
          <SaveLinkForm />
          <p className="text-sm text-muted">
            Saving from other sites:{' '}
            <Link to="/save" onClick={() => setOpen(false)} className="underline">
              get the bookmarklet
            </Link>
            .
          </p>
        </div>
      </Dialog>
    </>
  )
}

function Account({ user }: { user: User }) {
  const logout = useLogout()
  const navigate = useNavigate()
  return (
    <div className="flex flex-col gap-1 border-b border-line px-2 py-1.5 [grid-area:account] md:border-0 md:p-0">
      <div className="flex items-center gap-1 md:flex-col md:items-stretch md:gap-1">
        <InstallButton />
        <ShortcutsHelp />
        <div className="flex items-center gap-2 md:px-2">
          <p className="hidden min-w-0 flex-1 truncate text-sm text-muted md:block">
            Signed in as <strong className="text-ink">{user.userName}</strong>
          </p>
          <IconButton
            onClick={() =>
              logout.mutate(undefined, { onSuccess: () => navigate('/login', { replace: true }) })
            }
            disabled={logout.isPending}
            icon={LogOut}
            label="Sign out"
            className="ml-auto"
          />
        </div>
      </div>
      {logout.isError && (
        <p role="alert" className="text-sm text-danger">
          Sign-out failed. {errorMessage(logout.error)}
        </p>
      )}
    </div>
  )
}
