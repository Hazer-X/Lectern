import { Navigate, NavLink, Outlet, useLocation, useNavigate } from 'react-router'
import { errorMessage } from '../../api/client'
import { AppShell } from '../../components/AppShell'
import { ShortcutsHelp } from '../../components/ShortcutsHelp'
import { smallButtonClass } from '../../components/styles'
import { useReaderTheme } from '../settings/theme'
import { useLogout, useMe, type User } from './api'

/** Layout for every page that needs a signed-in user; signed-out visitors go to the sign-in page and come back after. */
export function SignedInLayout() {
  const me = useMe()
  const location = useLocation()
  useReaderTheme(Boolean(me.data))

  if (me.isPending) {
    return (
      <AppShell>
        <output className="block">Loading…</output>
      </AppShell>
    )
  }
  if (me.isError) {
    return (
      <AppShell>
        <p role="alert">Could not reach the server. Check your connection and reload the page.</p>
      </AppShell>
    )
  }
  if (!me.data) {
    const returnTo = encodeURIComponent(location.pathname + location.search)
    return <Navigate to={`/login?returnTo=${returnTo}`} replace />
  }

  return (
    <AppShell
      headerEnd={
        <div className="flex flex-wrap items-center justify-end gap-3">
          <ShortcutsHelp />
          <UserMenu user={me.data} />
        </div>
      }
      nav={<MainNav />}
    >
      <Outlet />
    </AppShell>
  )
}

const navLinks = [
  { to: '/', label: 'Inbox' },
  { to: '/archive', label: 'Archive' },
  { to: '/favorites', label: 'Favorites' },
  { to: '/tags', label: 'Tags' },
  { to: '/save', label: 'Save a link' },
]

/** NavLink marks the current page with aria-current="page". */
function MainNav() {
  return (
    <nav aria-label="Main" className="mt-2">
      <ul className="flex flex-wrap gap-4">
        {navLinks.map(({ to, label }) => (
          <li key={to}>
            <NavLink
              to={to}
              end
              className="underline-offset-4 hover:underline aria-[current=page]:font-semibold aria-[current=page]:underline"
            >
              {label}
            </NavLink>
          </li>
        ))}
      </ul>
    </nav>
  )
}

function UserMenu({ user }: { user: User }) {
  const logout = useLogout()
  const navigate = useNavigate()
  return (
    <div className="flex items-center gap-3 text-sm">
      <span>
        Signed in as <strong>{user.userName}</strong>
      </span>
      <button
        type="button"
        onClick={() =>
          logout.mutate(undefined, { onSuccess: () => navigate('/login', { replace: true }) })
        }
        disabled={logout.isPending}
        className={smallButtonClass}
      >
        Sign out
      </button>
      {logout.isError && (
        <p role="alert" className="text-danger">
          Sign-out failed. {errorMessage(logout.error)}
        </p>
      )}
    </div>
  )
}
