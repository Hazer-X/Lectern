import { htmlToDOM, type DOMNode, type Element, type Text } from 'html-react-parser'
import { createElement, Fragment, type ReactNode } from 'react'

/**
 * Second line of defence behind the server's sanitizer, with the same allowlist. Every element is rebuilt here from
 * allowed attributes only: the parser's own conversion to React is never used, because it would pass every attribute
 * through and render <script>/<style> contents as raw HTML.
 */
// prettier-ignore
const allowedTags = new Set([
  'p', 'br', 'hr', 'h1', 'h2', 'h3', 'h4', 'h5', 'h6', 'a', 'img', 'figure', 'figcaption', 'blockquote', 'pre',
  'code', 'ul', 'ol', 'li', 'em', 'strong', 'b', 'i', 'u', 's', 'sub', 'sup',
  'table', 'caption', 'thead', 'tbody', 'tfoot', 'tr', 'th', 'td',
])

/** Removed with everything inside them; any other unknown tag is unwrapped and its text kept. */
// prettier-ignore
const droppedWithContent = new Set([
  'script', 'style', 'noscript', 'template', 'iframe', 'frame', 'frameset', 'object', 'embed', 'applet',
  'svg', 'math', 'form', 'input', 'button', 'select', 'textarea', 'option', 'link', 'meta', 'base',
  'canvas', 'audio', 'video', 'source', 'track', 'head', 'title',
])

/** Elements that can't hold text, so whitespace between their children is left out (React warns about it). */
const noTextTags = new Set(['table', 'thead', 'tbody', 'tfoot', 'tr'])

const voidTags = new Set(['br', 'hr', 'img'])

const linkSchemes = new Set(['http:', 'https:', 'mailto:'])
const imageSchemes = new Set(['http:', 'https:'])

/** A highlighted stretch of the article, as offsets into `ParsedArticle.text`. */
export interface TextMark {
  id: number
  start: number
  end: number
  color: string
  hasNote: boolean
}

export interface ParsedArticle {
  nodes: DOMNode[]
  /** Exactly the text renderArticle shows, which is also the text content of what it renders. */
  text: string
}

let lastParsed: { html: string; article: ParsedArticle } | null = null

/** Remembers the last article, so the reader and the renderer parse it once between them. */
export function parseArticle(html: string): ParsedArticle {
  if (lastParsed?.html !== html) {
    const nodes = htmlToDOM(html)
    lastParsed = { html, article: { nodes, text: textOf(nodes, true) } }
  }
  return lastParsed.article
}

/*
 * Nodes are told apart by type, never with instanceof: the parser's builds bundle their own copy of the node classes,
 * and in some of them (e.g. under Node) instanceof against the exported classes is false for every node.
 */
const elementTypes = new Set(['tag', 'script', 'style'])
const isElement = (node: DOMNode): node is Element => elementTypes.has(node.type)
const isText = (node: DOMNode): node is Text => (node.type as string) === 'text'

const shows = (node: Text, textAllowed: boolean) => textAllowed || node.data.trim() !== ''

/** Unwrapped tags leave their children where the parent's rule applies. */
const childTextAllowed = (tag: string, textAllowed: boolean) =>
  allowedTags.has(tag) ? !noTextTags.has(tag) : textAllowed

/** Same rules as renderArticle: what that leaves out adds no text. */
function textOf(nodes: DOMNode[], textAllowed: boolean): string {
  let text = ''
  for (const node of nodes) {
    if (isText(node)) {
      if (shows(node, textAllowed)) text += node.data
    } else if (isElement(node)) {
      const tag = node.name.toLowerCase()
      if (!droppedWithContent.has(tag)) {
        text += textOf(node.children as DOMNode[], childTextAllowed(tag, textAllowed))
      }
    }
  }
  return text
}

/** The parsed article as React elements, with `marks` wrapped in <mark data-highlight-id>. */
export function renderArticle(nodes: DOMNode[], marks: TextMark[]): ReactNode {
  let offset = 0
  const renderNodes = (children: DOMNode[], textAllowed: boolean): ReactNode[] =>
    children.map((node, index) => {
      if (isText(node)) {
        if (!shows(node, textAllowed)) return null
        const start = offset
        offset += node.data.length
        return <Fragment key={index}>{markText(node.data, start, marks)}</Fragment>
      }
      if (isElement(node)) {
        return <Fragment key={index}>{renderElement(node, textAllowed, renderNodes)}</Fragment>
      }
      return null
    })
  return <>{renderNodes(nodes, true)}</>
}

function renderElement(
  element: Element,
  textAllowed: boolean,
  renderNodes: (children: DOMNode[], textAllowed: boolean) => ReactNode[],
): ReactNode {
  const tag = element.name.toLowerCase()
  if (droppedWithContent.has(tag)) return null
  const children = renderNodes(element.children as DOMNode[], childTextAllowed(tag, textAllowed))
  if (!allowedTags.has(tag)) return children

  const title = element.attribs.title
  switch (tag) {
    case 'a': {
      const href = safeUrl(element.attribs.href, linkSchemes)
      return (
        <a
          href={href}
          title={title}
          target={href ? '_blank' : undefined}
          rel={href ? 'noopener noreferrer' : undefined}
        >
          {children}
        </a>
      )
    }
    case 'img': {
      const src = imageUrl(element.attribs.src)
      if (!src) return null
      return (
        <img
          src={src}
          alt={element.attribs.alt ?? ''}
          title={title}
          loading="lazy"
          decoding="async"
          referrerPolicy="no-referrer"
        />
      )
    }
    case 'h1':
      // The page's own heading is the article title, so the article's headings start one level down.
      return <h2 title={title}>{children}</h2>
    case 'table':
      // Wide tables scroll inside the article instead of breaking narrow mobile viewports.
      return (
        <section aria-label="Scrollable table" className="article-table-wrap">
          <table title={title}>{children}</table>
        </section>
      )
    default:
      return voidTags.has(tag)
        ? createElement(tag, { title })
        : createElement(tag, { title }, children)
  }
}

/** One text node starting at `start`, its marked parts wrapped. Where marks overlap, the one starting last shows. */
function markText(data: string, start: number, marks: TextMark[]): ReactNode {
  const end = start + data.length
  const touching = marks.filter((mark) => mark.start < end && mark.end > start)
  if (touching.length === 0) return data

  const inside = touching
    .flatMap((mark) => [mark.start, mark.end])
    .filter((o) => o > start && o < end)
  const cuts = [...new Set([start, ...inside, end])].sort((a, b) => a - b)
  return cuts.slice(0, -1).map((from, index) => {
    const piece = data.slice(from - start, (cuts[index + 1] ?? end) - start)
    const mark = topMark(touching, from)
    if (!mark) return <Fragment key={index}>{piece}</Fragment>
    return (
      <mark
        key={index}
        data-highlight-id={mark.id}
        data-color={mark.color}
        data-note={mark.hasNote ? '' : undefined}
        tabIndex={-1}
      >
        {piece}
      </mark>
    )
  })
}

/** The mark covering the piece that starts at `from`: the innermost (latest start, then earliest end). */
function topMark(marks: TextMark[], from: number): TextMark | undefined {
  let top: TextMark | undefined
  for (const mark of marks) {
    if (mark.start > from || mark.end <= from) continue
    if (!top || mark.start > top.start || (mark.start === top.start && mark.end < top.end)) {
      top = mark
    }
  }
  return top
}

/** The URL if it is absolute and uses one of `schemes`; otherwise undefined, so the attribute is left out. */
function safeUrl(value: string | undefined, schemes: Set<string>): string | undefined {
  const url = value ? URL.parse(value) : null
  return url && schemes.has(url.protocol) ? url.href : undefined
}

/** https image sources only (the CSP allows no others): http ones are upgraded, anything else is dropped. */
function imageUrl(value: string | undefined): string | undefined {
  return safeUrl(value, imageSchemes)?.replace(/^http:/, 'https:')
}
