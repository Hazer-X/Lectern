import { useMemo } from 'react'
import { parseArticle, type TextMark } from '../reader/renderArticle'
import type { Highlight } from './api'
import { findAnchor } from './textOffsets'

const noMarks: TextMark[] = []

/** The highlights found in the article's text, as the renderer marks them. Empty until both are loaded. */
export function useMarks(
  html: string | undefined,
  highlights: Highlight[] | undefined,
): TextMark[] {
  return useMemo(
    () =>
      html === undefined || highlights === undefined
        ? noMarks
        : toMarks(parseArticle(html).text, highlights),
    [html, highlights],
  )
}

/** Highlights whose quote is no longer in `text` are left out. */
function toMarks(text: string, highlights: Highlight[]): TextMark[] {
  return highlights.flatMap((highlight) => {
    const span = findAnchor(text, highlight)
    if (!span) return []
    return [
      {
        id: highlight.id,
        ...span,
        color: highlight.color.toLowerCase(),
        hasNote: highlight.note !== null,
      },
    ]
  })
}
