import { Link, Navigate, useNavigate, useSearchParams } from 'react-router'
import { safeReturnTo, useAuthOptions, useLogin, useMe } from './api'
import { CredentialsForm } from './CredentialsForm'

export function LoginPage() {
  const [params] = useSearchParams()
  const navigate = useNavigate()
  const me = useMe()
  const options = useAuthOptions()
  const login = useLogin()
  const returnTo = safeReturnTo(params.get('returnTo'))

  if (me.data) return <Navigate to={returnTo} replace />

  return (
    <CredentialsForm
      title="Sign in"
      submitLabel="Sign in"
      pendingLabel="Signing in…"
      passwordAutoComplete="current-password"
      error={login.error}
      pending={login.isPending}
      onSubmit={(credentials, form) =>
        login.mutate(
          { ...credentials, rememberMe: form.get('rememberMe') === 'on' },
          { onSuccess: () => navigate(returnTo, { replace: true }) },
        )
      }
      extraFields={
        <label className="flex items-center gap-2">
          <input type="checkbox" name="rememberMe" className="size-4" />
          Keep me signed in on this device
        </label>
      }
      footer={
        options.data?.registrationOpen && (
          <p>
            No account yet?{' '}
            <Link to="/register" className="font-medium underline">
              Create one
            </Link>
          </p>
        )
      }
    />
  )
}
