/**
 * Highlights are stored as offsets into the article's text: all its text nodes joined, counted in UTF-16 code units
 * (JavaScript string indexes, the same as the server's string lengths). The renderer counts the same text.
 */
export interface TextSpan {
  start: number
  end: number
}

/** What the server needs to store a highlight, and to find it again if the text ever shifts. */
export interface Anchor {
  quote: string
  prefix: string
  suffix: string
  startOffset: number
  endOffset: number
}

/** An anchor as the server returns it: no context is stored as null. */
export type StoredAnchor = Omit<Anchor, 'prefix' | 'suffix'> & {
  prefix: string | null
  suffix: string | null
}

/** How much text on each side of a highlight is kept for finding it again. */
export const contextLength = 32

/** The part of `range` inside `root` as offsets into root's text; null when that part holds no text. */
export function offsetsOf(root: Node, range: Range): TextSpan | null {
  if (!range.intersectsNode(root)) return null
  const whole = root.ownerDocument!.createRange()
  whole.selectNodeContents(root)
  const start = offsetAt(whole, range.startContainer, range.startOffset)
  const end = offsetAt(whole, range.endContainer, range.endOffset)
  return end > start ? { start, end } : null
}

/** A boundary point as a text offset, clamped to the text of `whole`. */
function offsetAt(whole: Range, node: Node, offset: number): number {
  const position = whole.comparePoint(node, offset)
  if (position < 0) return 0
  if (position > 0) return whole.toString().length
  const before = whole.cloneRange()
  before.setEnd(node, offset)
  return before.toString().length
}

/** The span without whitespace at either end; null when nothing else is left. */
export function trimSpan(text: string, span: TextSpan): TextSpan | null {
  let { start, end } = span
  while (start < end && /\s/.test(text.charAt(start))) start++
  while (end > start && /\s/.test(text.charAt(end - 1))) end--
  return end > start ? { start, end } : null
}

/** The span with its quote and some text around it. The context never splits a character made of two code units. */
export function anchorOf(text: string, { start, end }: TextSpan): Anchor {
  let prefix = text.slice(Math.max(0, start - contextLength), start)
  let suffix = text.slice(end, end + contextLength)
  if (isLowSurrogate(prefix.charCodeAt(0))) prefix = prefix.slice(1)
  if (isHighSurrogate(suffix.charCodeAt(suffix.length - 1))) suffix = suffix.slice(0, -1)
  return { quote: text.slice(start, end), prefix, suffix, startOffset: start, endOffset: end }
}

const isHighSurrogate = (code: number) => code >= 0xd800 && code <= 0xdbff
const isLowSurrogate = (code: number) => code >= 0xdc00 && code <= 0xdfff

/**
 * Where a stored highlight is in `text`: at its offsets while the quote is still there; otherwise the copy of the
 * quote with the most matching context, then the one nearest its old place. Null when the quote is gone.
 */
export function findAnchor(text: string, anchor: StoredAnchor): TextSpan | null {
  const { quote, prefix, suffix, startOffset, endOffset } = anchor
  if (text.slice(startOffset, endOffset) === quote) return { start: startOffset, end: endOffset }

  let best: { start: number; score: number; distance: number } | null = null
  for (let start = text.indexOf(quote); start !== -1; start = text.indexOf(quote, start + 1)) {
    const score =
      (prefix && text.endsWith(prefix, start) ? 1 : 0) +
      (suffix && text.startsWith(suffix, start + quote.length) ? 1 : 0)
    const distance = Math.abs(start - startOffset)
    if (!best || score > best.score || (score === best.score && distance < best.distance)) {
      best = { start, score, distance }
    }
  }
  return best && { start: best.start, end: best.start + quote.length }
}
