import { useMemo } from 'react'
import { parseArticle, renderArticle, type TextMark } from './renderArticle'

const noMarks: TextMark[] = []

/**
 * The article's sanitized HTML as React elements, through a second allowlist (see renderArticle), with `marks`
 * wrapped in <mark data-highlight-id>. Never uses dangerouslySetInnerHTML.
 */
export function ArticleRenderer({ html, marks = noMarks }: { html: string; marks?: TextMark[] }) {
  const { nodes } = parseArticle(html)
  return useMemo(() => renderArticle(nodes, marks), [nodes, marks])
}
