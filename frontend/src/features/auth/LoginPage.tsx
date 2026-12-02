import { useState } from 'react'
import { Link, Navigate, useNavigate, useSearchParams } from 'react-router'
import { secondaryButtonClass } from '../../components/styles'
import { safeReturnTo, useAuthOptions, useLogin, useMe } from './api'
import { CredentialsForm } from './CredentialsForm'

/** Error codes the single sign-on completion sends back as ?error=. */
const singleSignOnErrors: Record<string, string> = {
  'sso-failed': 'Single sign-on did not complete. Please try again.',
  'registration-closed': 'That account is not registered here, and registration is closed.',
  'locked-out': 'This account is temporarily locked. Try again later.',
}

export function LoginPage() {
  const [params] = useSearchParams()
  const navigate = useNavigate()
  const me = useMe()
  const options = useAuthOptions()
  const login = useLogin()
  const [rememberMe, setRememberMe] = useState(false)
  const returnTo = safeReturnTo(params.get('returnTo'))
  const singleSignOnError = singleSignOnErrors[params.get('error') ?? '']
  const oidc = options.data?.oidc

  if (me.data) return <Navigate to={returnTo} replace />

  const oidcHref = `/api/auth/oidc/login?returnTo=${encodeURIComponent(returnTo)}${rememberMe ? '&rememberMe=true' : ''}`

  return (
    <CredentialsForm
      title="Sign in"
      submitLabel="Sign in"
      pendingLabel="Signing in…"
      passwordAutoComplete="current-password"
      error={login.error ?? singleSignOnError}
      pending={login.isPending}
      onSubmit={(credentials) =>
        login.mutate(
          { ...credentials, rememberMe },
          { onSuccess: () => navigate(returnTo, { replace: true }) },
        )
      }
      extraFields={
        <label className="flex items-center gap-2">
          <input
            type="checkbox"
            name="rememberMe"
            checked={rememberMe}
            onChange={(event) => setRememberMe(event.target.checked)}
            className="size-4"
          />
          Keep me signed in on this device
        </label>
      }
      footer={
        <div className="flex flex-col gap-4">
          {oidc && (
            // A full-page navigation: the provider's sign-in page can't run inside fetch().
            <a href={oidcHref} className={`${secondaryButtonClass} text-center`}>
              Sign in with {oidc.displayName}
            </a>
          )}
          {options.data?.registrationOpen && (
            <p>
              No account yet?{' '}
              <Link to="/register" className="font-medium underline">
                Create one
              </Link>
            </p>
          )}
        </div>
      }
    />
  )
}
