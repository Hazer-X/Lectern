import { render } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { ArticleRenderer } from './ArticleRenderer'
import { parseArticle, type TextMark } from './renderArticle'

function renderHtml(html: string, marks: TextMark[] = []): HTMLElement {
  return render(
    <div data-testid="article">
      <ArticleRenderer html={html} marks={marks} />
    </div>,
  ).getByTestId('article')
}

function mark(id: number, start: number, end: number, overrides: Partial<TextMark> = {}): TextMark {
  return { id, start, end, color: 'yellow', hasNote: false, ...overrides }
}

/** Every attribute name in the rendered output, e.g. to prove no event handler survived. */
function attributeNames(container: HTMLElement): string[] {
  return [...container.querySelectorAll('*')].flatMap((element) =>
    element.getAttributeNames().filter((name) => name !== 'data-testid'),
  )
}

describe('ArticleRenderer drops dangerous markup the server let through', () => {
  it.each([
    ['script', '<p>Hi</p><script>alert(1)</script>', '<p>Hi</p>'],
    ['style', '<style>body{display:none}</style><p>Hi</p>', '<p>Hi</p>'],
    ['iframe', '<iframe src="https://evil.example"></iframe><p>Hi</p>', '<p>Hi</p>'],
    ['svg onload', '<svg onload="alert(1)"><circle/></svg><p>Hi</p>', '<p>Hi</p>'],
    ['form', '<form action="https://evil.example"><input name="x"><button>Go</button></form>', ''],
    ['object/embed', '<object data="x.swf"></object><embed src="x.swf">', ''],
    [
      'noscript mXSS',
      '<noscript><p title="</noscript><img src=x onerror=alert(1)>"></p></noscript>',
      '',
    ],
    ['template', '<template><img src="https://a.example/x.png"></template>', ''],
    ['meta refresh', '<meta http-equiv="refresh" content="0;url=https://evil.example">', ''],
  ])('%s', (_name, html, expected) => {
    expect(renderHtml(html).innerHTML).toBe(expected)
  })

  it('keeps no event handlers, styles, classes or ids', () => {
    const container = renderHtml(
      '<p onclick="alert(1)" style="color:red" class="x" id="y" title="Note">Text</p>' +
        '<img src="https://a.example/i.png" onerror="alert(1)" alt="Pic">',
    )

    expect(attributeNames(container).sort()).toEqual(
      ['alt', 'decoding', 'loading', 'referrerpolicy', 'src', 'title'].sort(),
    )
    expect(container.querySelector('p')).toHaveTextContent('Text')
  })

  it.each([
    'javascript:alert(1)',
    'JaVaScRiPt:alert(1)',
    'data:text/html,<script>alert(1)</script>',
    'vbscript:msgbox(1)',
    '/relative/path',
    '',
  ])('drops the link target %s but keeps the text', (href) => {
    const link = renderHtml(`<a href="${href}">Click</a>`).querySelector('a')

    expect(link).toHaveTextContent('Click')
    expect(link).not.toHaveAttribute('href')
    expect(link).not.toHaveAttribute('target')
  })

  it.each(['javascript:alert(1)', 'data:image/svg+xml,<svg onload=alert(1)>', 'x'])(
    'drops images whose source is %s',
    (src) => {
      expect(renderHtml(`<p>A<img src="${src}" alt="x">B</p>`).innerHTML).toBe('<p>AB</p>')
    },
  )

  it('unwraps unknown tags and keeps their text', () => {
    expect(renderHtml('<div><span>One</span> <custom-tag>two</custom-tag></div>').innerHTML).toBe(
      'One two',
    )
  })

  it('shows markup inside text as text', () => {
    const container = renderHtml('<p>&lt;img src=x onerror=alert(1)&gt;</p>')

    expect(container.querySelector('img')).toBeNull()
    expect(container).toHaveTextContent('<img src=x onerror=alert(1)>')
  })
})

describe('ArticleRenderer', () => {
  it('opens links in a new tab without telling the site where the reader came from', () => {
    const link = renderHtml(
      '<a href="https://example.com/next" title="Next">Next</a> <a href="mailto:a@example.com">Mail</a>',
    ).querySelectorAll('a')

    expect(link[0]).toHaveAttribute('href', 'https://example.com/next')
    expect(link[0]).toHaveAttribute('target', '_blank')
    expect(link[0]).toHaveAttribute('rel', 'noopener noreferrer')
    expect(link[0]).toHaveAttribute('title', 'Next')
    expect(link[1]).toHaveAttribute('href', 'mailto:a@example.com')
  })

  it('loads images lazily, without a referrer, and over https', () => {
    const images = renderHtml(
      '<img src="http://cdn.example.com/a.png" alt="A"><img src="https://cdn.example.com/b.png">',
    ).querySelectorAll('img')

    expect(images[0]).toHaveAttribute('src', 'https://cdn.example.com/a.png')
    expect(images[0]).toHaveAttribute('alt', 'A')
    expect(images[0]).toHaveAttribute('loading', 'lazy')
    expect(images[0]).toHaveAttribute('referrerpolicy', 'no-referrer')
    // An image without alt text is treated as decoration rather than read out by its file name.
    expect(images[1]).toHaveAttribute('alt', '')
  })

  it('renders the allowed structure, with article headings below the page title', () => {
    const container = renderHtml(
      '<h1>Part</h1><h3>Sub</h3><ul><li>One</li></ul><blockquote><p>Quote</p></blockquote>' +
        '<pre><code>x &lt; y</code></pre><table><tbody><tr><td>Cell</td></tr></tbody></table><hr><p>A<br>B</p>',
    )

    expect(container.innerHTML).toBe(
      '<h2>Part</h2><h3>Sub</h3><ul><li>One</li></ul><blockquote><p>Quote</p></blockquote>' +
        '<pre><code>x &lt; y</code></pre><section aria-label="Scrollable table" class="article-table-wrap"><table><tbody><tr><td>Cell</td></tr></tbody></table></section><hr><p>A<br>B</p>',
    )
  })
})

describe('ArticleRenderer highlights', () => {
  it('counts exactly the text it shows, so offsets match the page', () => {
    const html =
      '<p>A <b>bold</b> word</p>\n<table>\n <tbody>\n  <tr>\n   <td>cell</td>\n  </tr>\n </tbody>\n</table>' +
      '<script>hidden()</script><custom-tag>kept</custom-tag><img src="https://a.example/x.png" alt="Pic">' +
      '<pre>\nline\n  indented</pre><p>&lt;tag&gt; &amp; 🙂</p>'

    expect(renderHtml(html).textContent).toBe(parseArticle(html).text)
  })

  it('marks highlights without changing the text, even across paragraphs and inline elements', () => {
    const html = '<p>One <em>two</em></p><p>three four</p>'

    const container = renderHtml(html, [mark(7, 4, 12, { color: 'green', hasNote: true })])

    const marks = [...container.querySelectorAll('mark')]
    expect(marks.map((m) => m.textContent)).toEqual(['two', 'three'])
    expect(marks.every((m) => m.dataset.highlightId === '7' && m.dataset.color === 'green')).toBe(
      true,
    )
    expect(marks[0]).toHaveAttribute('data-note')
    expect(container.querySelector('em > mark')).not.toBeNull()
    expect(container.textContent).toBe('One twothree four')
  })

  it('shows the innermost highlight where two overlap', () => {
    const container = renderHtml('<p>abcdefghij</p>', [mark(1, 0, 8), mark(2, 3, 5)])

    expect(
      [...container.querySelectorAll('mark')].map((m) => [m.textContent, m.dataset.highlightId]),
    ).toEqual([
      ['abc', '1'],
      ['de', '2'],
      ['fgh', '1'],
    ])
    expect(container.querySelector('p')).toHaveTextContent(/^abcdefghij$/)
  })

  it('shows the shorter highlight where two start together', () => {
    const container = renderHtml('<p>abcdefghij</p>', [mark(1, 0, 8), mark(2, 0, 3)])

    expect(
      [...container.querySelectorAll('mark')].map((m) => [m.textContent, m.dataset.highlightId]),
    ).toEqual([
      ['abc', '2'],
      ['defgh', '1'],
    ])
  })

  it('keeps highlights out of links’ way and marks nothing past the text', () => {
    const container = renderHtml('<p>See <a href="https://example.com/">this page</a>.</p>', [
      mark(1, 4, 8),
      mark(2, 100, 120),
    ])

    expect(container.querySelector('a > mark')).toHaveTextContent('this')
    expect(container.querySelectorAll('mark')).toHaveLength(1)
  })
})
