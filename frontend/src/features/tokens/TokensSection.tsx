import { Copy, KeyRound } from 'lucide-react'
import { useEffect, useRef, useState, type FormEvent } from 'react'
import { ErrorAlert } from '../../components/ErrorAlert'
import { formatDate } from '../../components/formatDate'
import { inputClass, primaryButtonClass, secondaryButtonClass } from '../../components/styles'
import { TextField } from '../../components/TextField'
import {
  maxTokenNameLength,
  useCreateToken,
  useRevokeToken,
  useTokens,
  type ApiToken,
  type CreatedToken,
} from './api'

/** Personal API tokens for the iOS Shortcut and scripts. They can only save links. */
export function TokensSection() {
  const tokens = useTokens()
  const create = useCreateToken()

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    const form = event.currentTarget
    const name = String(new FormData(form).get('name')).trim()
    create.mutate(name, { onSuccess: () => form.reset() })
  }

  return (
    <section aria-labelledby="tokens-heading" className="mt-10 border-t border-line pt-8">
      <h2 id="tokens-heading" className="text-lg font-semibold">
        API tokens
      </h2>
      <p className="mt-1 text-sm text-muted">
        A token lets the iOS Shortcut or a script save links to your library. It can only save
        links: it can't read your library or change anything else.
      </p>

      <form onSubmit={submit} className="mt-4 flex flex-col gap-3">
        {create.isError && <ErrorAlert error={create.error} />}
        <TextField
          label="Token name"
          name="name"
          hint="Where you'll use it, for example “iPhone Shortcut”."
          maxLength={maxTokenNameLength}
          autoComplete="off"
          required
        />
        <div>
          <button type="submit" disabled={create.isPending} className={primaryButtonClass}>
            <KeyRound aria-hidden="true" className="size-4" />
            Create token
          </button>
        </div>
      </form>

      {create.data && <NewToken token={create.data} onDone={() => create.reset()} />}

      {tokens.isPending && <output className="mt-6 block">Loading…</output>}
      {tokens.isError && (
        <div className="mt-6">
          <ErrorAlert error={tokens.error} />
        </div>
      )}
      {tokens.data?.length === 0 && <p className="mt-6 text-sm text-muted">No tokens yet.</p>}
      {tokens.data && tokens.data.length > 0 && (
        <ul aria-label="Your API tokens" className="mt-6 flex flex-col divide-y divide-line">
          {tokens.data.map((token) => (
            <li key={token.id} className="py-3">
              <TokenRow token={token} />
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}

/** Shown once, right after creating: the server never returns the secret again. */
function NewToken({ token, onDone }: { token: CreatedToken; onDone: () => void }) {
  const input = useRef<HTMLInputElement>(null)
  const [status, setStatus] = useState('')

  useEffect(() => {
    input.current?.focus()
    input.current?.select()
  }, [token.token])

  const copy = () => {
    // navigator.clipboard is undefined outside secure contexts, so it must fail inside the promise chain.
    Promise.resolve()
      .then(() => navigator.clipboard.writeText(token.token))
      .then(
        () => setStatus('Copied.'),
        () => {
          input.current?.select()
          setStatus('Copying was blocked: press Ctrl+C (or ⌘C) to copy the selected token.')
        },
      )
  }

  return (
    <div className="mt-4 flex flex-col gap-3 rounded-lg border border-line p-4">
      <TextField
        ref={input}
        label={`New token “${token.name}”`}
        name="token"
        hint="Copy it now. It won't be shown again."
        readOnly
        value={token.token}
        className={`${inputClass} font-mono text-sm`}
      />
      <div className="flex flex-wrap items-center gap-2">
        <button type="button" onClick={copy} className={secondaryButtonClass}>
          <Copy aria-hidden="true" className="size-4" />
          Copy token
        </button>
        <button type="button" onClick={onDone} className={secondaryButtonClass}>
          Done
        </button>
        <output className="text-sm text-muted">{status}</output>
      </div>
    </div>
  )
}

function TokenRow({ token }: { token: ApiToken }) {
  const revoke = useRevokeToken()
  const lastUsed = token.lastUsedAt ? `Last used ${formatDate(token.lastUsedAt)}` : 'Never used'

  const confirmRevoke = () => {
    if (window.confirm(`Revoke “${token.name}”? Anything using it stops saving links.`))
      revoke.mutate(token.id)
  }

  return (
    <div className="flex flex-col gap-2">
      {revoke.isError && <ErrorAlert error={revoke.error} />}
      <div className="flex flex-wrap items-center gap-3">
        <span className="font-medium">{token.name}</span>
        <span className="text-sm text-muted">
          Created {formatDate(token.createdAt)} · {lastUsed}
        </span>
        <button
          type="button"
          onClick={confirmRevoke}
          disabled={revoke.isPending}
          aria-label={`Revoke “${token.name}”`}
          className="text-sm underline"
        >
          Revoke
        </button>
      </div>
    </div>
  )
}
