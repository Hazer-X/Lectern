const linkPattern = /https?:\/\/\S+/gi

// Sentence punctuation that follows a link in shared text but is rarely part of it.
const trailingPunctuation = /[.,;:!?'")\]}]+$/

/**
 * The link to save from what a bookmarklet or a share sheet passed in. Android apps often put the link inside
 * `text` ("Look at this https://…") instead of `url`, and a few put it in `title`. Returns null when none of them
 * holds an http(s) link.
 */
export function extractSharedUrl(
  url: string | null,
  text: string | null,
  title: string | null,
): string | null {
  const candidates = [url?.trim(), ...linksIn(text), ...linksIn(title)]
  return candidates.find((candidate) => candidate !== undefined && isHttpUrl(candidate)) ?? null
}

function linksIn(value: string | null): string[] {
  return (value?.match(linkPattern) ?? []).map((link) => link.replace(trailingPunctuation, ''))
}

function isHttpUrl(value: string): boolean {
  try {
    const { protocol } = new URL(value)
    return protocol === 'http:' || protocol === 'https:'
  } catch {
    return false
  }
}
