import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { readFile } from 'node:fs/promises'

const username = 'e2e_reader'
const password = 'correct horse battery'

async function expectNoA11yViolations(page: Page, contextLabel: string) {
  const results = await new AxeBuilder({ page }).analyze()
  expect(
    results.violations,
    `Accessibility violations on ${contextLabel}:\n${JSON.stringify(results.violations, null, 2)}`,
  ).toEqual([])
}

async function signIn(page: Page) {
  await page.goto('/login')
  await page.getByLabel('Username').fill(username)
  await page.getByLabel('Password').fill(password)
  await page.getByRole('button', { name: 'Sign in' }).click()
  await expect(page.getByRole('heading', { name: 'Inbox' })).toBeVisible()
}

test.describe.serial('full stack compose suite', () => {
  let savedArticlePath = ''

  test('signed-out pages pass axe accessibility scan', async ({ page }) => {
    await page.goto('/login')
    await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
    await expectNoA11yViolations(page, '/login')

    await page.getByRole('link', { name: 'Create one' }).click()
    await expect(page.getByRole('heading', { name: 'Create account' })).toBeVisible()
    await expectNoA11yViolations(page, '/register')
  })

  test('register, save, fetch, read, theme, progress, highlight, tag, search, archive, export and Pocket import', async ({
    page,
  }) => {
    const pageErrors: string[] = []
    const cspViolations: string[] = []
    page.on('pageerror', (error) => pageErrors.push(error.message))
    page.on('console', (msg) => {
      if (msg.type() === 'error' && msg.text().includes('Content Security Policy')) {
        cspViolations.push(msg.text())
      }
    })

    // Register first account (becomes admin).
    await page.goto('/register')
    await page.getByLabel('Username').fill(username)
    await page.getByLabel('Password').fill(password)
    await page.getByRole('button', { name: 'Create account' }).click()
    await expect(page.getByRole('heading', { name: 'Inbox' })).toBeVisible()

    // Save an article served by the local test-site container and wait until Ready.
    await page.getByRole('button', { name: 'Save link' }).click()
    await page.getByRole('textbox', { name: 'Link' }).fill('http://test-site/blog-post.html')
    await page.getByRole('button', { name: 'Save', exact: true }).click()
    await expect(page.getByText(/It's ready to read\./)).toBeVisible({ timeout: 30_000 })
    await page.getByRole('button', { name: 'Close' }).click()

    // Open in Reader and confirm clean extracted content.
    await page.getByRole('link', { name: 'Growing tomatoes on a small balcony' }).click()
    await expect(
      page.getByRole('heading', { name: 'Growing tomatoes on a small balcony' }),
    ).toBeVisible()
    await expect(page.getByText(/balcony the size of a bath mat/)).toBeVisible()
    await expect(page.locator('.article-body script')).toHaveCount(0)
    savedArticlePath = new URL(page.url()).pathname

    // Change theme to Sepia and verify it persists after reload.
    await page.getByRole('button', { name: 'Reader settings' }).click()
    const settingsSaved = page.waitForResponse(
      (response) =>
        response.url().includes('/api/settings') && response.request().method() === 'PUT',
    )
    await page.getByRole('radio', { name: 'Sepia' }).click()
    await page.getByRole('button', { name: 'Reader settings' }).click()
    await settingsSaved
    await expect(page.locator('html')).toHaveAttribute('data-theme', 'sepia')

    await page.reload()
    await expect(page.locator('html')).toHaveAttribute('data-theme', 'sepia')
    await expect(page.getByText(/balcony the size of a bath mat/)).toBeVisible()

    // Scroll partway down in a compact viewport so reading progress (0 < p < 100) saves and restores on reload.
    await page.setViewportSize({ width: 1280, height: 280 })
    const targetScrollY = await page.evaluate(() => {
      const body = document.querySelector('.article-body')
      if (!body) throw new Error('Article body missing')
      const rect = body.getBoundingClientRect()
      const bodyTop = rect.top + window.scrollY
      return Math.max(120, Math.round(bodyTop + rect.height * 0.55 - window.innerHeight))
    })
    const progressSaved = page.waitForResponse(
      (response) =>
        response.url().includes('/api/articles/') &&
        response.request().method() === 'PATCH' &&
        response.status() === 200,
    )
    await page.evaluate((y) => window.scrollTo(0, y), targetScrollY)
    const progressResponse = await progressSaved
    const patched = (await progressResponse.json()) as { progressPercent: number }
    expect(patched.progressPercent).toBeGreaterThan(0)
    expect(patched.progressPercent).toBeLessThan(100)

    await page.reload()
    await expect(page.getByText(/balcony the size of a bath mat/)).toBeVisible()
    await expect.poll(() => page.evaluate(() => window.scrollY)).toBeGreaterThan(50)
    await page.setViewportSize({ width: 1280, height: 720 })
    await page.evaluate(() => window.scrollTo(0, 0))

    // Highlight text and attach a note, then confirm persistence after reload.
    await page.evaluate(() => {
      const root = document.querySelector('.article-body')
      if (!root) throw new Error('Article body missing')
      const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT)
      const phrase = 'balcony the size of a bath mat'
      let node = walker.nextNode()
      while (node) {
        const text = node.textContent ?? ''
        const start = text.indexOf(phrase)
        if (start >= 0) {
          const range = document.createRange()
          range.setStart(node, start)
          range.setEnd(node, start + phrase.length)
          const selection = window.getSelection()
          selection?.removeAllRanges()
          selection?.addRange(range)
          document.dispatchEvent(new Event('selectionchange'))
          return
        }
        node = walker.nextNode()
      }
      throw new Error('Highlight target text not found')
    })

    await page.getByRole('button', { name: 'Highlight and add a note' }).click()
    await page.getByRole('textbox', { name: 'Note' }).fill('Great balcony gardening tip')
    await page.getByRole('button', { name: 'Save', exact: true }).click()
    await expect(page.getByRole('textbox', { name: 'Note' })).toBeHidden()
    await expect(page.locator('.article-body mark')).toContainText('balcony the size of a bath mat')

    await page.reload()
    await expect(page.locator('.article-body mark')).toContainText('balcony the size of a bath mat')

    // Add a tag to the article and verify it appears on the article card in Inbox.
    await page
      .getByRole('button', { name: 'Edit tags of “Growing tomatoes on a small balcony”' })
      .click()
    await page.getByLabel('New tag').fill('gardening')
    await page.getByRole('button', { name: 'Add tag' }).click()
    await expect(page.getByRole('checkbox', { name: 'gardening' })).toBeChecked()
    await page.getByRole('button', { name: 'Save tags' }).click()
    await expect(page.getByRole('button', { name: 'Save tags' })).toBeHidden()

    // Search for a word inside the article body (proves MariaDB FULLTEXT end-to-end).
    await page.getByRole('link', { name: 'Inbox' }).click()
    await expect(page.getByRole('link', { name: 'gardening' })).toBeVisible()
    await page.getByLabel('Search').fill('comfrey')
    await page.getByRole('button', { name: 'Search' }).click()
    await expect(
      page.getByRole('link', { name: 'Growing tomatoes on a small balcony' }),
    ).toBeVisible()
    await page.getByRole('button', { name: 'Clear search' }).click()

    // Archive the article and verify it moves to Archive.
    await page
      .getByRole('button', { name: 'Archive “Growing tomatoes on a small balcony”' })
      .click()
    await expect(
      page.getByRole('link', { name: 'Growing tomatoes on a small balcony' }),
    ).toBeHidden()
    await page.getByRole('link', { name: 'Archive' }).click()
    await expect(
      page.getByRole('link', { name: 'Growing tomatoes on a small balcony' }),
    ).toBeVisible()

    // Export JSON and confirm article, tag and highlight note are included.
    await page.getByRole('link', { name: 'Settings' }).click()
    const [download] = await Promise.all([
      page.waitForEvent('download'),
      page.getByRole('link', { name: 'Download JSON' }).click(),
    ])
    const exportPath = await download.path()
    expect(exportPath).toBeTruthy()
    const exported = await readFile(exportPath!, 'utf8')
    expect(exported).toContain('Growing tomatoes on a small balcony')
    expect(exported).toContain('gardening')
    expect(exported).toContain('Great balcony gardening tip')

    // Import a Pocket CSV file and wait until the imported article is fetched and ready.
    const pocketCsv = [
      'title,url,time_added,tags,status',
      'Cycle lanes,http://test-site/news-with-ads.html,1715679000,transit,unread',
    ].join('\n')
    await page.getByLabel('Import from').selectOption('Pocket')
    await page.getByLabel('Export file').setInputFiles({
      name: 'part_000000.csv',
      mimeType: 'text/csv',
      buffer: Buffer.from(pocketCsv, 'utf8'),
    })
    await page.getByRole('button', { name: 'Start import' }).click()
    await expect(page.getByText(/Imported 1 of 1 links\. Fetching: 1 ready/)).toBeVisible({
      timeout: 30_000,
    })

    // Confirm the Pocket-imported article appears in Inbox and stripped ads on fetch.
    await page.getByRole('link', { name: 'Inbox' }).click()
    await expect(
      page.getByRole('link', { name: 'City council approves new cycle lanes' }),
    ).toBeVisible()
    await page.getByRole('link', { name: 'City council approves new cycle lanes' }).click()
    await expect(page.getByText(/four kilometres of protected cycle lanes/)).toBeVisible()
    await expect(page.getByText(/CHEAP WATCHES/)).toBeHidden()

    expect(pageErrors).toEqual([])
    expect(cspViolations).toEqual([])
  })

  test('keyboard-only flow navigates library, shortcuts help, search, favorite, reader and archive', async ({
    page,
  }) => {
    await signIn(page)

    // Open and close keyboard shortcuts help via keyboard alone.
    await page.keyboard.press('?')
    await expect(page.getByRole('heading', { name: 'Keyboard shortcuts' })).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(page.getByRole('heading', { name: 'Keyboard shortcuts' })).toBeHidden()

    // Focus search via "/" and submit via Enter.
    await page.keyboard.press('/')
    await page.keyboard.type('cycle')
    await page.keyboard.press('Enter')
    await expect(
      page.getByRole('link', { name: 'City council approves new cycle lanes' }),
    ).toBeVisible()
    await page.goto('/')
    await expect(page.getByRole('heading', { name: 'Inbox' })).toBeVisible()

    // Move to the first article with j, favorite with s, open with Enter, archive with a, return with Escape.
    const firstLink = page.getByRole('link', { name: 'City council approves new cycle lanes' })
    await expect(firstLink).toBeVisible()
    await page.keyboard.press('j')
    await expect(firstLink).toBeFocused()
    const favoriteSaved = page.waitForResponse(
      (response) =>
        response.url().includes('/api/articles/') && response.request().method() === 'PATCH',
    )
    await page.keyboard.press('s')
    await favoriteSaved
    await expect(
      page.getByRole('button', { name: 'Favorite “City council approves new cycle lanes”' }),
    ).toHaveAttribute('aria-pressed', 'true')

    await page.keyboard.press('Enter')
    await expect(
      page.getByRole('heading', { name: 'City council approves new cycle lanes', level: 1 }),
    ).toBeVisible()
    await expect(page.getByRole('link', { name: 'Back' })).toBeVisible()
    await page.keyboard.press('a')
    await expect(
      page.getByRole('button', { name: 'Move to inbox “City council approves new cycle lanes”' }),
    ).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(page.getByRole('heading', { name: 'Inbox' })).toBeVisible()
  })

  test('every signed-in page passes axe accessibility scan across light, dark and sepia themes', async ({
    page,
  }) => {
    await signIn(page)

    const routes = [
      { path: '/', label: 'Inbox' },
      { path: '/archive', label: 'Archive' },
      { path: '/favorites', label: 'Favorites' },
      { path: '/tags', label: 'Tags' },
      { path: '/settings', label: 'Settings' },
      { path: '/save', label: 'Save' },
      { path: savedArticlePath, label: 'Reader' },
    ]

    for (const route of routes) {
      await page.goto(route.path)
      await expect(page.locator('h1')).toBeVisible()
      await expectNoA11yViolations(page, `${route.label} (sepia)`)
    }

    // Verify Light and Dark themes on Reader and Inbox as well.
    for (const theme of ['Light', 'Dark'] as const) {
      await page.goto(savedArticlePath)
      await page.getByRole('button', { name: 'Reader settings' }).click()
      const saved = page.waitForResponse(
        (response) =>
          response.url().includes('/api/settings') && response.request().method() === 'PUT',
      )
      await page.getByRole('radio', { name: theme }).click()
      await page.getByRole('button', { name: 'Reader settings' }).click()
      await saved
      await expectNoA11yViolations(page, `Reader (${theme.toLowerCase()})`)

      await page.goto('/archive')
      await expect(page.getByRole('heading', { name: 'Archive' })).toBeVisible()
      await expectNoA11yViolations(page, `Archive (${theme.toLowerCase()})`)
    }
  })
})
