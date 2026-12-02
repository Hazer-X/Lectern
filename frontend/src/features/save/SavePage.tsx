import { useEffect, useRef, type FormEvent } from 'react'
import { Link, useSearchParams } from 'react-router'
import { ErrorAlert } from '../../components/ErrorAlert'
import { primaryButtonClass } from '../../components/styles'
import { TextField } from '../../components/TextField'
import { isBeingFetched, useArticle, useSaveArticle, type ArticleSummary } from '../articles/api'
import { bookmarkletCode } from './bookmarklet'
import { extractSharedUrl } from './extractSharedUrl'

/**
 * Target of the bookmarklet (/save?url=…&title=…). Saving needs a click: if the page saved on load, any website
 * could link here and make this server fetch an address of its choosing.
 */
export function SavePage() {
  const [params] = useSearchParams()
  const sharedUrl = extractSharedUrl(params.get('url'), params.get('text'), params.get('title'))
  const sharedTitle = sharedUrl ? params.get('title') : null
  const save = useSaveArticle()

  const handleSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    save.mutate(String(new FormData(event.currentTarget).get('url')))
  }

  return (
    <>
      <h1 className="text-2xl font-semibold">Save a link</h1>
      {save.data ? (
        <SavedArticle id={save.data.id} onSaveAnother={save.reset} />
      ) : (
        <form key={sharedUrl} onSubmit={handleSubmit} className="mt-6 flex flex-col gap-4">
          {save.isError && <ErrorAlert error={save.error} />}
          {sharedTitle && <p className="font-medium break-words">{sharedTitle}</p>}
          <TextField
            label="Link"
            name="url"
            inputMode="url"
            autoComplete="off"
            defaultValue={sharedUrl ?? ''}
            required
          />
          <button type="submit" disabled={save.isPending} className={primaryButtonClass}>
            {save.isPending ? 'Saving…' : 'Save'}
          </button>
        </form>
      )}
      <BookmarkletHelp />
    </>
  )
}

function SavedArticle({ id, onSaveAnother }: { id: number; onSaveAnother: () => void }) {
  const article = useArticle(id)
  return (
    <div className="mt-6 flex flex-col gap-4">
      <output className="block">{article.data && statusMessage(article.data)}</output>
      <div className="flex gap-4">
        <Link to="/" className="font-medium underline">
          Go to your library
        </Link>
        <button type="button" onClick={onSaveAnother} className="font-medium underline">
          Save another link
        </button>
      </div>
    </div>
  )
}

function statusMessage(article: ArticleSummary): string {
  const name = article.title ?? article.url
  if (isBeingFetched(article)) return `Saved. Fetching ${name}…`
  if (article.status === 'Ready') return `Saved “${name}”. It's ready to read.`
  if (article.status === 'Failed')
    return `Saved, but Lectern could not fetch the article: ${article.failureReason}`
  // Pending with a reason: the last attempt failed and a retry is scheduled.
  return `Saved. Lectern could not fetch it yet (${article.failureReason}) and will try again later.`
}

function BookmarkletHelp() {
  const link = useRef<HTMLAnchorElement>(null)
  useEffect(() => {
    // React refuses javascript: links in JSX. This one is generated here and only opens this server's /save page.
    link.current?.setAttribute('href', bookmarkletCode(window.location.origin))
  }, [])

  return (
    <section aria-labelledby="bookmarklet-heading" className="mt-10 border-t border-slate-200 pt-6">
      <h2 id="bookmarklet-heading" className="text-lg font-semibold">
        Save from any page
      </h2>
      <p className="mt-2 text-slate-700">
        Drag this button to your bookmarks bar. On any article, click the bookmark to bring the link
        here.
      </p>
      <a
        ref={link}
        href="#bookmarklet-heading"
        onClick={(event) => event.preventDefault()}
        className="mt-3 inline-block rounded border border-slate-900 px-4 py-2 font-medium focus:outline-2 focus:outline-offset-2 focus:outline-slate-900"
      >
        Save to Lectern
      </a>
    </section>
  )
}
