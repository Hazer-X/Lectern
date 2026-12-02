import { expect, test } from '@playwright/test'

test.beforeEach(async ({ request }) => {
  await request.post('/__test/reset')
})

test('passes Chromium PWA manifest and installability checks with zero CSP errors', async ({
  page,
}) => {
  const pageErrors: string[] = []
  const consoleErrors: string[] = []
  page.on('pageerror', (error) => pageErrors.push(error.message))
  page.on('console', (msg) => {
    // Expected 401 from /api/auth/me when visiting / while signed out.
    if (msg.type() === 'error' && !msg.text().includes('401 (Unauthorized)')) {
      consoleErrors.push(msg.text())
    }
  })

  await page.goto('/')
  await page.waitForFunction(() => navigator.serviceWorker.ready.then(() => true))

  const cdp = await page.context().newCDPSession(page)
  const manifestResult = await cdp.send('Page.getAppManifest')
  expect(manifestResult.errors).toEqual([])
  expect(manifestResult.data).toBeTruthy()

  const manifest = JSON.parse(manifestResult.data!) as {
    name: string
    short_name: string
    display: string
    start_url: string
    icons: { src: string; sizes: string; purpose?: string }[]
    share_target?: { action: string; method: string; params: Record<string, string> }
  }
  expect(manifest.name).toBe('Lectern')
  expect(manifest.display).toBe('standalone')
  expect(manifest.start_url).toBe('/')
  expect(manifest.icons.some((icon) => icon.sizes === '192x192')).toBe(true)
  expect(manifest.icons.some((icon) => icon.sizes === '512x512' && icon.purpose === 'any')).toBe(
    true,
  )
  expect(
    manifest.icons.some((icon) => icon.sizes === '512x512' && icon.purpose === 'maskable'),
  ).toBe(true)
  expect(manifest.share_target?.action).toBe('/save')
  expect(manifest.share_target?.params).toEqual({ title: 'title', text: 'text', url: 'url' })

  const { installabilityErrors } = await cdp.send('Page.getInstallabilityErrors')
  expect(installabilityErrors).toEqual([])

  expect(pageErrors).toEqual([])
  expect(consoleErrors).toEqual([])
})
