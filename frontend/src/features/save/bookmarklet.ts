/**
 * The bookmarklet's code: opens this server's /save page for the current tab's address and title.
 * void() matters: a javascript: link whose code returns a string replaces the page with that string.
 */
export function bookmarkletCode(origin: string): string {
  const savePage = JSON.stringify(`${origin}/save?url=`)
  return `javascript:void(location.href=${savePage}+encodeURIComponent(location.href)+'&title='+encodeURIComponent(document.title))`
}
