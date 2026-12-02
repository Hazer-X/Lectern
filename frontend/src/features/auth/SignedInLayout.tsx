import { Navigate, Outlet, useLocation, useNavigate } from 'react-router'
import { errorMessage } from '../../api/client'
import { AppShell } from '../../components/AppShell'
import { useLogout, useMe, type User } from './api'

/** Layout for every page that needs a signed-in user; signed-out visitors go to the sign-in page and come back after. */
export function SignedInLayout() {
  const me = useMe()
  const location = useLocation()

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
    <AppShell headerEnd={<UserMenu user={me.data} />}>
      <Outlet />
    </AppShell>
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
        className="rounded border border-slate-400 px-3 py-1 focus:outline-2 focus:outline-offset-2 focus:outline-slate-900"
      >
        Sign out
      </button>
      {logout.isError && (
        <p role="alert" className="text-red-800">
          Sign-out failed. {errorMessage(logout.error)}
        </p>
      )}
    </div>
  )
}
