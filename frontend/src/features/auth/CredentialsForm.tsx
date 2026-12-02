import type { FormEvent, ReactNode } from 'react'
import { errorMessage } from '../../api/client'
import { AppShell } from '../../components/AppShell'
import { TextField } from '../../components/TextField'
import type { Credentials } from './api'

interface CredentialsFormProps {
  title: string
  submitLabel: string
  pendingLabel: string
  passwordAutoComplete: 'current-password' | 'new-password'
  passwordHint?: string
  minPasswordLength?: number
  error: unknown
  pending: boolean
  /** Turns the submit button off, e.g. while registration is closed. */
  submitDisabled?: boolean
  onSubmit: (credentials: Credentials, form: FormData) => void
  extraFields?: ReactNode
  footer?: ReactNode
}

/** The username + password page shared by sign-in and registration. */
export function CredentialsForm(props: CredentialsFormProps) {
  const handleSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    props.onSubmit(
      { userName: String(form.get('userName')), password: String(form.get('password')) },
      form,
    )
  }

  return (
    <AppShell>
      <div className="mx-auto max-w-sm">
        <h1 className="text-2xl font-semibold">{props.title}</h1>
        <form onSubmit={handleSubmit} className="mt-6 flex flex-col gap-4">
          {props.error != null && (
            <p
              role="alert"
              className="rounded border border-red-700 bg-red-50 px-3 py-2 text-red-800"
            >
              {errorMessage(props.error)}
            </p>
          )}
          <TextField label="Username" name="userName" autoComplete="username" required />
          <TextField
            label="Password"
            name="password"
            type="password"
            autoComplete={props.passwordAutoComplete}
            minLength={props.minPasswordLength}
            hint={props.passwordHint}
            required
          />
          {props.extraFields}
          <button
            type="submit"
            disabled={props.pending || props.submitDisabled}
            className="rounded bg-slate-900 px-4 py-2 font-medium text-white focus:outline-2 focus:outline-offset-2 focus:outline-slate-900 disabled:opacity-60"
          >
            {props.pending ? props.pendingLabel : props.submitLabel}
          </button>
        </form>
        {props.footer && <div className="mt-6 text-slate-700">{props.footer}</div>}
      </div>
    </AppShell>
  )
}
