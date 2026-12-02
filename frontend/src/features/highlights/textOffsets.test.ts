import { afterEach, describe, expect, it } from 'vitest'
import { anchorOf, contextLength, findAnchor, offsetsOf, trimSpan } from './textOffsets'

function article(html: string): HTMLElement {
  const root = document.createElement('div')
  root.innerHTML = html
  document.body.append(root)
  return root
}

/** The first text node whose text includes `text`. */
function textNode(root: Node, text: string): Text {
  const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT)
  for (let node = walker.nextNode(); node; node = walker.nextNode()) {
    if (node.textContent?.includes(text)) return node as Text
  }
  throw new Error(`No text node with “${text}”.`)
}

/** A range from the start of `from` (in its text node) to the end of `to`. */
function rangeOver(root: Node, from: string, to: string): Range {
  const range = document.createRange()
  const start = textNode(root, from)
  const end = textNode(root, to)
  range.setStart(start, start.data.indexOf(from))
  range.setEnd(end, end.data.indexOf(to) + to.length)
  return range
}

afterEach(() => {
  document.body.replaceChildren()
})

describe('offsetsOf', () => {
  it('counts from the start of the article text', () => {
    const root = article('<p>The quick brown fox.</p>')

    expect(offsetsOf(root, rangeOver(root, 'quick', 'brown'))).toEqual({ start: 4, end: 15 })
  })

  it('handles selections that cross paragraphs and inline elements', () => {
    const root = article('<p>One <em>two</em></p><ul><li>three</li><li>four</li></ul>')
    const range = rangeOver(root, 'two', 'four')

    const span = offsetsOf(root, range)!

    expect(span).toEqual({ start: 4, end: 16 })
    expect(root.textContent!.slice(span.start, span.end)).toBe('twothreefour')
  })

  it('counts text split by existing highlights like one text node', () => {
    const root = article('<p>The <mark>quick</mark> brown <mark>fox</mark>.</p>')

    expect(offsetsOf(root, rangeOver(root, 'brown', 'fox'))).toEqual({ start: 10, end: 19 })
  })

  it('understands boundaries between elements as well as inside text', () => {
    const root = article('<p>One</p><p>Two</p><p>Three</p>')
    const range = document.createRange()
    range.setStart(root, 1)
    range.setEnd(root.children[2]!, 0)

    expect(offsetsOf(root, range)).toEqual({ start: 3, end: 6 })
  })

  it('keeps only the part of a selection inside the article', () => {
    const title = article('<h1>Title</h1>')
    const root = article('<p>Body text here.</p>')
    const range = document.createRange()
    range.setStart(textNode(title, 'Title'), 2)
    range.setEnd(textNode(root, 'Body'), 4)

    expect(offsetsOf(root, range)).toEqual({ start: 0, end: 4 })
  })

  it('is null for selections outside the article or without text', () => {
    const outside = article('<p>Elsewhere</p>')
    const root = article('<p>Body</p>')
    const empty = document.createRange()
    empty.setStart(textNode(root, 'Body'), 2)

    expect(offsetsOf(root, rangeOver(outside, 'Else', 'where'))).toBeNull()
    expect(offsetsOf(root, empty)).toBeNull()
  })
})

describe('trimSpan', () => {
  it('drops whitespace at both ends', () => {
    expect(trimSpan('a  word \n b', { start: 1, end: 9 })).toEqual({ start: 3, end: 7 })
  })

  it('is null when only whitespace is selected', () => {
    expect(trimSpan('a   b', { start: 1, end: 4 })).toBeNull()
  })
})

describe('anchorOf', () => {
  it('keeps the quote and up to 32 characters on each side', () => {
    const text = `${'p'.repeat(40)}QUOTE${'s'.repeat(40)}`

    expect(anchorOf(text, { start: 40, end: 45 })).toEqual({
      quote: 'QUOTE',
      prefix: 'p'.repeat(contextLength),
      suffix: 's'.repeat(contextLength),
      startOffset: 40,
      endOffset: 45,
    })
  })

  it('never cuts an emoji in half at the edge of the context', () => {
    // 🙂 is two code units; the 32-unit window would start or end between them.
    const text = `🙂${'p'.repeat(31)}QUOTE${'s'.repeat(31)}🙂`
    const start = text.indexOf('QUOTE')

    const anchor = anchorOf(text, { start, end: start + 5 })

    expect(anchor.prefix).toBe('p'.repeat(31))
    expect(anchor.suffix).toBe('s'.repeat(31))
  })

  it('has empty context at the edges of the text', () => {
    expect(anchorOf('Whole', { start: 0, end: 5 })).toMatchObject({ prefix: '', suffix: '' })
  })
})

describe('findAnchor', () => {
  const stored = {
    quote: 'fox',
    prefix: 'brown ',
    suffix: ' jumps',
    startOffset: 16,
    endOffset: 19,
  }

  it('uses the stored offsets while the quote is still there', () => {
    expect(findAnchor('The quick brown fox jumps.', stored)).toEqual({ start: 16, end: 19 })
  })

  it('finds the quote again when the text before it changed', () => {
    expect(findAnchor('A quick brown fox jumps.', stored)).toEqual({ start: 14, end: 17 })
  })

  it('prefers the copy with matching context over a nearer one', () => {
    const text = 'The fox sat. Later the brown fox jumps.'

    expect(findAnchor(text, stored)).toEqual({ start: 29, end: 32 })
  })

  it('takes the copy nearest the old place when the context matches none', () => {
    const text = `fox ${'x'.repeat(10)} fox ${'x'.repeat(40)} fox`

    expect(findAnchor(text, { ...stored, prefix: null, suffix: null })).toEqual({
      start: 15,
      end: 18,
    })
  })

  it('is null when the quote is gone', () => {
    expect(findAnchor('The quick brown dog jumps.', stored)).toBeNull()
  })
})
