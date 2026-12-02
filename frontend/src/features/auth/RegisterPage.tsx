import { Link, Navigate, useNavigate } from 'react-router'
import { useAuthOptions, useMe, useRegister } from './api'
import { CredentialsForm } from './CredentialsForm'

/** Must match the Api's Identity password rule (Password.RequiredLength). */
const minPasswordLength = 10

export function RegisterPage() {
  const navigate = useNavigate()
  const me = useMe()
  const options = useAuthOptions()
  const register = useRegister()

  if (me.data) return <Navigate to="/" replace />

  const closed = options.data?.registrationOpen === false
  return (
    <CredentialsForm
      title="Create account"
      submitLabel="Create account"
      pendingLabel="Creating account…"
      passwordAutoComplete="new-password"
      minPasswordLength={minPasswordLength}
      passwordHint={`At least ${minPasswordLength} characters. A few random words work well.`}
      error={register.error}
      pending={register.isPending}
      submitDisabled={closed}
      onSubmit={(credentials) =>
        register.mutate(credentials, { onSuccess: () => navigate('/', { replace: true }) })
      }
      footer={
        <p>
          {closed && 'Registration is closed on this server. '}
          Already have an account?{' '}
          <Link to="/login" className="font-medium underline">
            Sign in
          </Link>
        </p>
      }
    />
  )
}
