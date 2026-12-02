import { useEffect, useRef } from 'react'
import { useSearchParams } from 'react-router'
import { secondaryButtonClass } from '../../components/styles'
import { bookmarkletCode } from './bookmarklet'
import { extractSharedUrl } from './extractSharedUrl'
import { SaveLinkForm } from './SaveLinkForm'

/**
 * Target of the bookmarklet (/save?url=…&title=…). Saving needs a click: if the page saved on load, any website
 * could link here and make this server fetch an address of its choosing.
 */
export function SavePage() {
  const [params] = useSearchParams()
  const sharedUrl = extractSharedUrl(params.get('url'), params.get('text'), params.get('title'))

  return (
    <>
      <h1 className="text-2xl font-semibold">Save a link</h1>
      <div className="mt-6">
        <SaveLinkForm
          key={sharedUrl}
          defaultUrl={sharedUrl ?? undefined}
          title={sharedUrl ? params.get('title') : null}
        />
      </div>
      <BookmarkletHelp />
    </>
  )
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
        className={`mt-3 inline-block ${secondaryButtonClass}`}
      >
        Save to Lectern
      </a>
    </section>
  )
}
