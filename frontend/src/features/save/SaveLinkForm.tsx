import type { FormEvent } from 'react'
import { ErrorAlert } from '../../components/ErrorAlert'
import { primaryButtonClass } from '../../components/styles'
import { TextField } from '../../components/TextField'
import {
  articleName,
  isBeingFetched,
  useArticle,
  useSaveArticle,
  type ArticleSummary,
} from '../articles/api'

interface SaveLinkFormProps {
  /** Prefills the link, e.g. from the bookmarklet. */
  defaultUrl?: string
  /** The page title that came with a shared link, shown above it. */
  title?: string | null
}

/** Saves a link, then follows the article's fetch status until it is ready, failed or waiting for a retry. */
export function SaveLinkForm({ defaultUrl = '', title }: SaveLinkFormProps) {
  const save = useSaveArticle()

  const handleSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    save.mutate(String(new FormData(event.currentTarget).get('url')))
  }

  if (save.data) return <SavedArticle id={save.data.id} onSaveAnother={save.reset} />

  return (
    <form onSubmit={handleSubmit} className="flex flex-col gap-4">
      {save.isError && <ErrorAlert error={save.error} />}
      {title && <p className="font-medium break-words">{title}</p>}
      <TextField
        label="Link"
        name="url"
        inputMode="url"
        autoComplete="off"
        defaultValue={defaultUrl}
        placeholder="https://"
        required
      />
      <button type="submit" disabled={save.isPending} className={primaryButtonClass}>
        {save.isPending ? 'Saving…' : 'Save'}
      </button>
    </form>
  )
}

function SavedArticle({ id, onSaveAnother }: { id: number; onSaveAnother: () => void }) {
  const article = useArticle(id)
  return (
    <div className="flex flex-col gap-4">
      <output className="block">{article.data && statusMessage(article.data)}</output>
      <button type="button" onClick={onSaveAnother} className="self-start font-medium underline">
        Save another link
      </button>
    </div>
  )
}

function statusMessage(article: ArticleSummary): string {
  const name = articleName(article)
  if (isBeingFetched(article)) return `Saved. Fetching ${name}…`
  if (article.status === 'Ready') return `Saved “${name}”. It's ready to read.`
  if (article.status === 'Failed')
    return `Saved, but Lectern could not fetch the article: ${article.failureReason}`
  // Pending with a reason: the last attempt failed and a retry is scheduled.
  return `Saved. Lectern could not fetch it yet (${article.failureReason}) and will try again later.`
}
