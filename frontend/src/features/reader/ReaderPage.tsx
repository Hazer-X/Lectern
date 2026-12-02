import { ArrowLeft, ExternalLink } from 'lucide-react'
import { Fragment, useEffect, useRef, useState } from 'react'
import { Link, useLocation, useNavigate, useParams } from 'react-router'
import { ApiError } from '../../api/client'
import { ErrorAlert } from '../../components/ErrorAlert'
import { NotFoundPage } from '../../components/NotFoundPage'
import { focusRing, iconButtonClass } from '../../components/styles'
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
import { useHighlights } from '../highlights/api'
import { HighlightDialog } from '../highlights/HighlightDialog'
import { HighlightsPanel } from '../highlights/HighlightsPanel'
import { useMarks } from '../highlights/marks'
import { SelectionToolbar } from '../highlights/SelectionToolbar'
import { useMarkActivation } from '../highlights/useMarkActivation'
import { dismissSelection } from '../highlights/useTextSelection'
import { defaultSettings, useReaderSettings } from '../settings/api'
import { ArticleRenderer } from './ArticleRenderer'
import type { TextMark } from './renderArticle'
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
  const highlights = useHighlights(id, content.data !== undefined)
  const marks = useMarks(content.data?.html, highlights.data)
  // Opened by clicking a highlight, from the highlights list, or after "Highlight and add a note".
  const [editingHighlight, setEditingHighlight] = useState<number | null>(null)
  useDocumentTitle(article.data ? articleName(article.data) : null)
  useKeyboardShortcuts({
    a: () => {
      if (article.data) actions.toggleArchived(article.data)
    },
    s: () => {
      if (article.data) actions.toggleFavorite(article.data)
    },
    // While the settings are open, Esc closes them (the panel handles that). With text selected, it only unselects.
    ...(settingsOpen ? {} : { Escape: () => dismissSelection() || goBack() }),
  })

  if (article.isPending) return <output>Loading…</output>
  if (article.isError && article.error instanceof ApiError && article.error.status === 404) {
    return <NotFoundPage />
  }
  const summary = article.data
  if (!summary) return <ErrorAlert error={article.error} />
  return (
    <article className="flex flex-col gap-6">
      {/* Stays at the top while reading, so the actions never sit between the title and the text. */}
      <div className="sticky top-0 z-10 flex items-center justify-between gap-2 border-b border-line bg-page py-2">
        <BackLink />
        <div className="flex items-center gap-0.5">
          <a
            href={content.data?.canonicalUrl ?? summary.url}
            target="_blank"
            rel="noopener noreferrer"
            title="Open the original"
            className={iconButtonClass}
          >
            <ExternalLink aria-hidden="true" className="size-5" />
            <span className="sr-only">Open the original (opens in a new tab)</span>
          </a>
          <ArticleActions
            article={summary}
            onArchive={() => actions.toggleArchived(summary)}
            onFavorite={() => actions.toggleFavorite(summary)}
            onDelete={() => actions.confirmDelete(summary, () => void navigate('/'))}
          />
          <HighlightsPanel highlights={highlights} marks={marks} onEdit={setEditingHighlight} />
          <ReaderSettingsPanel open={settingsOpen} onOpenChange={setSettingsOpen} />
        </div>
      </div>
      {actions.problem && <ErrorAlert error={actions.problem} />}
      <header className="flex flex-col gap-3">
        <h1
          lang={content.data?.language ?? undefined}
          className="text-3xl leading-tight font-bold tracking-tight break-words md:text-4xl"
        >
          {articleName(summary)}
        </h1>
        <ArticleDetails summary={summary} content={content.data} />
      </header>
      <ArticleBody
        article={summary}
        content={content}
        marks={marks}
        onEditHighlight={setEditingHighlight}
      />
      {/* Outside the text, so its words never count as article text. */}
      <HighlightDialog
        articleId={id}
        highlight={highlights.data?.find((highlight) => highlight.id === editingHighlight)}
        onClose={() => setEditingHighlight(null)}
      />
    </article>
  )
}

interface ArticleTextProps {
  article: ArticleSummary
  content: ArticleContent
  marks: TextMark[]
  onEditHighlight: (highlightId: number) => void
}

/** The text once it is fetched; until then, why there is nothing to read yet. */
function ArticleBody({
  content,
  ...text
}: Omit<ArticleTextProps, 'content'> & { content: ReturnType<typeof useArticleContent> }) {
  if (text.article.status !== 'Ready') return <NotReady article={text.article} />
  if (content.isPending) return <output>Loading the article…</output>
  if (!content.data) return <ErrorAlert error={content.error} />
  return <ArticleText {...text} content={content.data} />
}

/**
 * The article in the reader's font, size and line width, resuming where reading stopped. Selected text can be
 * highlighted; a highlight opens for editing when clicked.
 */
function ArticleText({ article, content, marks, onEditHighlight }: ArticleTextProps) {
  const body = useRef<HTMLDivElement>(null)
  const settings = useReaderSettings().data ?? defaultSettings
  useReadingProgress(article, body)
  useMarkActivation(body, onEditHighlight)
  return (
    <>
      <div
        ref={body}
        lang={content.language ?? undefined}
        data-font={settings.fontFamily.toLowerCase()}
        style={{ fontSize: `${settings.fontSize}px`, maxWidth: `${settings.lineWidth}ch` }}
        className="article-body"
      >
        <ArticleRenderer html={content.html} marks={marks} />
      </div>
      <SelectionToolbar articleId={article.id} root={body} onAddNote={onEditHighlight} />
    </>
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
      className={`inline-flex items-center gap-1.5 rounded-md px-2 py-1.5 text-sm font-medium text-muted hover:bg-subtle hover:text-ink ${focusRing}`}
    >
      <ArrowLeft aria-hidden="true" className="size-5 sm:size-4" />
      {/* Icon-only on narrow phones, where the toolbar needs the room. */}
      <span className="sr-only sm:not-sr-only">Back</span>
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
