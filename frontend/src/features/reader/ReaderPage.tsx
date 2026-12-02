import { Fragment, useEffect, useRef, useState } from 'react'
import { Link, useLocation, useNavigate, useParams } from 'react-router'
import { ApiError } from '../../api/client'
import { ErrorAlert } from '../../components/ErrorAlert'
import { NotFoundPage } from '../../components/NotFoundPage'
import { useKeyboardShortcuts } from '../../components/useKeyboardShortcuts'
import { ArticleActions } from '../articles/ArticleActions'
import {
  articleName,
  isBeingFetched,
  useArticle,
  useArticleContent,
  type ArticleContent,
  type ArticleSummary,
} from '../articles/api'
import { useArticleActions } from '../articles/useArticleActions'
import { defaultSettings, useReaderSettings } from '../settings/api'
import { ArticleRenderer } from './ArticleRenderer'
import { ReaderSettingsPanel } from './ReaderSettingsPanel'
import { useReadingProgress } from './useReadingProgress'

/** /articles/:id. Anything but a positive whole number is not an article address. */
export function ReaderPage() {
  const { id = '' } = useParams()
  if (!/^[1-9]\d*$/.test(id)) return <NotFoundPage />
  // Keyed, so moving to another article starts with fresh state (e.g. a closed tag editor).
  return <Reader key={id} id={Number(id)} />
}

function Reader({ id }: { id: number }) {
  const article = useArticle(id)
  const content = useArticleContent(id, article.data?.status === 'Ready')
  const actions = useArticleActions()
  const navigate = useNavigate()
  const goBack = useGoBack()
  const [settingsOpen, setSettingsOpen] = useState(false)
  useDocumentTitle(article.data ? articleName(article.data) : null)
  useKeyboardShortcuts({
    a: () => {
      if (article.data) actions.toggleArchived(article.data)
    },
    s: () => {
      if (article.data) actions.toggleFavorite(article.data)
    },
    // While the settings are open, Esc closes them (the panel handles that).
    ...(settingsOpen ? {} : { Escape: goBack }),
  })

  if (article.isPending) return <output>Loading…</output>
  if (article.isError) {
    if (article.error instanceof ApiError && article.error.status === 404) return <NotFoundPage />
    return <ErrorAlert error={article.error} />
  }

  const summary = article.data
  return (
    <article className="flex flex-col gap-6">
      <BackLink />
      <header className="flex flex-col gap-2">
        <h1 lang={content.data?.language ?? undefined} className="text-3xl font-bold break-words">
          {articleName(summary)}
        </h1>
        <ArticleDetails summary={summary} content={content.data} />
        <a
          href={content.data?.canonicalUrl ?? summary.url}
          target="_blank"
          rel="noopener noreferrer"
          className="self-start text-sm font-medium underline underline-offset-2"
        >
          Open the original <span className="sr-only">(opens in a new tab)</span>
        </a>
      </header>
      {actions.problem && <ErrorAlert error={actions.problem} />}
      <ArticleActions
        article={summary}
        onArchive={() => actions.toggleArchived(summary)}
        onFavorite={() => actions.toggleFavorite(summary)}
        onDelete={() => actions.confirmDelete(summary, () => void navigate('/'))}
      />
      <ReaderSettingsPanel open={settingsOpen} onOpenChange={setSettingsOpen} />
      <div className="border-t border-line pt-6">
        <ArticleBody article={summary} content={content} />
      </div>
    </article>
  )
}

/** The text once it is fetched; until then, why there is nothing to read yet. */
function ArticleBody({
  article,
  content,
}: {
  article: ArticleSummary
  content: ReturnType<typeof useArticleContent>
}) {
  if (article.status !== 'Ready') return <NotReady article={article} />
  if (content.isPending) return <output>Loading the article…</output>
  if (content.isError) return <ErrorAlert error={content.error} />
  return <ArticleText article={article} content={content.data} />
}

/** The article in the reader's font, size and line width, resuming where reading stopped. */
function ArticleText({ article, content }: { article: ArticleSummary; content: ArticleContent }) {
  const body = useRef<HTMLDivElement>(null)
  const settings = useReaderSettings().data ?? defaultSettings
  useReadingProgress(article, body)
  return (
    <div
      ref={body}
      lang={content.language ?? undefined}
      data-font={settings.fontFamily.toLowerCase()}
      style={{ fontSize: `${settings.fontSize}px`, maxWidth: `${settings.lineWidth}ch` }}
      className="article-body"
    >
      <ArticleRenderer html={content.html} />
    </div>
  )
}

/** Back where the reader came from; the inbox when the article was opened directly. */
function useGoBack(): () => void {
  const location = useLocation()
  const navigate = useNavigate()
  const cameFromTheApp = location.key !== 'default'
  return () => void (cameFromTheApp ? navigate(-1) : navigate('/'))
}

function BackLink() {
  const goBack = useGoBack()
  return (
    <Link
      to="/"
      onClick={(event) => {
        event.preventDefault()
        goBack()
      }}
      className="self-start text-sm font-medium underline underline-offset-2"
    >
      ← Back
    </Link>
  )
}

/** Site · byline · publish date · reading time, whichever are known. */
function ArticleDetails({
  summary,
  content,
}: {
  summary: ArticleSummary
  content: ArticleContent | undefined
}) {
  const published = content?.publishedAt
  const details = [
    summary.siteName,
    content?.byline,
    published ? (
      <time key="published" dateTime={published}>
        {dateFormat.format(new Date(published))}
      </time>
    ) : null,
    summary.readingMinutes ? `${summary.readingMinutes} min read` : null,
  ].filter(Boolean)
  if (details.length === 0) return null

  return (
    <p className="text-sm text-muted">
      {details.map((detail, index) => (
        <Fragment key={index}>
          {index > 0 && ' · '}
          <span>{detail}</span>
        </Fragment>
      ))}
    </p>
  )
}

const dateFormat = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium' })

/** Why there is nothing to read yet. Live, so the change is announced when polling updates it. */
function NotReady({ article }: { article: ArticleSummary }) {
  let message: string
  if (isBeingFetched(article)) {
    message = 'Fetching this article. It will appear here when it is ready.'
  } else if (article.status === 'Failed') {
    message = `Could not fetch this article. ${article.failureReason} You can still read it on the original site.`
  } else {
    message = `The last attempt to fetch this article failed. ${article.failureReason} Lectern will try again.`
  }
  return <output className="block">{message}</output>
}

/** Names the browser tab (and history entry) after the article. */
function useDocumentTitle(title: string | null) {
  useEffect(() => {
    if (title === null) return
    const previous = document.title
    document.title = `${title} · Lectern`
    return () => {
      document.title = previous
    }
  }, [title])
}
