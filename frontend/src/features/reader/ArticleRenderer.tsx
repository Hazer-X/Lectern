import parse, {
  domToReact,
  Element,
  type DOMNode,
  type HTMLReactParserOptions,
} from 'html-react-parser'
import { createElement, type ReactElement } from 'react'

/**
 * Second line of defence behind the server's sanitizer, with the same allowlist. Every element is rebuilt here from
 * allowed attributes only: the parser's default conversion is never used for elements, because it would pass every
 * attribute through and render <script>/<style> contents as raw HTML.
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

const voidTags = new Set(['br', 'hr', 'img'])

const linkSchemes = new Set(['http:', 'https:', 'mailto:'])
const imageSchemes = new Set(['http:', 'https:'])

/** The article's sanitized HTML as React elements. Never uses dangerouslySetInnerHTML. */
export function ArticleRenderer({ html }: { html: string }) {
  return <>{parse(html, options)}</>
}

const options: HTMLReactParserOptions = {
  replace: (node) => (node instanceof Element ? renderElement(node) : undefined),
}

function renderElement(element: Element): ReactElement {
  const tag = element.name.toLowerCase()
  if (droppedWithContent.has(tag)) return <></>
  const children = domToReact(element.children as DOMNode[], options)
  if (!allowedTags.has(tag)) return <>{children}</>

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
      if (!src) return <></>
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
    default:
      return voidTags.has(tag)
        ? createElement(tag, { title })
        : createElement(tag, { title }, children)
  }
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
