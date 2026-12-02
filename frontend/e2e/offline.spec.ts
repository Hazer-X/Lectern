import { expect, test } from '@playwright/test'

test.beforeEach(async ({ request }) => {
  await request.post('/__test/reset')
})

test('reads a cached article offline after reload, archives it offline, and syncs on reconnect', async ({
  context,
  page,
  request,
}) => {
  await page.goto('/')
  await page.getByLabel('Username').fill('alice')
  await page.getByLabel('Password').fill('correct horse battery')
  await page.getByRole('button', { name: 'Sign in' }).click()

  // Wait for the service worker to activate and control this page so offline reload works.
  await page.waitForFunction(() => navigator.serviceWorker.ready.then(() => true))
  await page.getByRole('link', { name: 'Offline Reading Guide' }).click()
  await expect(
    page.getByText('Offline reading keeps your saved articles available anywhere.'),
  ).toBeVisible()

  // Reload once while online if this was the first visit so the SW controls the page, then ensure IndexedDB flushed.
  const controlled = await page.evaluate(() => Boolean(navigator.serviceWorker.controller))
  if (!controlled) {
    await page.reload()
    await expect(
      page.getByText('Offline reading keeps your saved articles available anywhere.'),
    ).toBeVisible()
  }
  await page.waitForTimeout(300)

  // Go offline and reload: the app must boot from persisted cache and still open the article.
  await context.setOffline(true)
  await expect(page.getByText(/You are offline/)).toBeVisible()

  await page.reload()
  await expect(page.getByText(/You are offline/)).toBeVisible()
  await expect(
    page.getByText('Offline reading keeps your saved articles available anywhere.'),
  ).toBeVisible()

  // Archive while offline: UI updates immediately, server is still unchanged.
  await page.getByRole('button', { name: 'Archive “Offline Reading Guide”' }).click()
  await expect(
    page.getByRole('button', { name: 'Move to inbox “Offline Reading Guide”' }),
  ).toBeVisible()

  const beforeReconnect = (await (await request.get('/__test/articles/1')).json()) as {
    isArchived: boolean
  }
  expect(beforeReconnect.isArchived).toBe(false)

  // Reconnect: queued mutation syncs automatically and server reflects the archived state.
  await context.setOffline(false)
  await expect(page.getByText(/You are offline/)).toBeHidden()

  await expect
    .poll(async () => {
      const response = await request.get('/__test/articles/1')
      return ((await response.json()) as { isArchived: boolean }).isArchived
    })
    .toBe(true)

  // Sign out clears service-worker runtime caches so article bodies do not stay on a shared device.
  await page.getByRole('button', { name: 'Sign out' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()

  const hasContentCache = await page.evaluate(() => caches.has('lectern-article-content'))
  expect(hasContentCache).toBe(false)
})
