import { Navigate, Outlet, useLocation } from 'react-router'
import { AppShell } from '../../components/AppShell'
import { useReaderTheme } from '../settings/theme'
import { AppLayout } from '../shell/AppLayout'
import { useMe } from './api'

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
  // Keep showing the app when /me is already in the persisted cache (e.g. offline boot).
  if (me.isError && me.data === undefined) {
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
    <AppLayout user={me.data}>
      <Outlet />
    </AppLayout>
  )
}
