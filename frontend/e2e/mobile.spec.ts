import { expect, test } from '@playwright/test'

test.beforeEach(async ({ request }) => {
  await request.post('/__test/reset')
})

test('supports main library, reader, wide tables, and share target flows on phones', async ({
  page,
}) => {
  await page.goto('/')
  await page.getByLabel('Username').fill('alice')
  await page.getByLabel('Password').fill('correct horse battery')
  await page.getByRole('button', { name: 'Sign in' }).click()

  await expect(page.getByRole('heading', { name: 'Inbox' })).toBeVisible()
  const inboxOverflow = await page.evaluate(
    () => document.documentElement.scrollWidth > window.innerWidth,
  )
  expect(inboxOverflow).toBe(false)

  // Save a link via the mobile floating Save button.
  await page.getByRole('button', { name: 'Save link' }).click()
  await page.getByRole('textbox', { name: 'Link' }).fill('https://example.com/mobile-post')
  await page.getByRole('button', { name: 'Save', exact: true }).click()
  await expect(page.getByText(/It's ready to read\./)).toBeVisible()
  await page.getByRole('button', { name: 'Close' }).click()

  // Open an article with a wide table and confirm the table scrolls without overflowing the page.
  await page.getByRole('link', { name: 'Offline Reading Guide' }).click()
  await expect(
    page.getByText('Offline reading keeps your saved articles available anywhere.'),
  ).toBeVisible()

  const readerOverflow = await page.evaluate(
    () => document.documentElement.scrollWidth > window.innerWidth,
  )
  expect(readerOverflow).toBe(false)

  // Archive from the reader and navigate with the bottom tab bar.
  await page.getByRole('button', { name: 'Archive “Offline Reading Guide”' }).click()
  await page.getByRole('link', { name: 'Archive' }).click()
  await expect(page.getByRole('link', { name: 'Offline Reading Guide' })).toBeVisible()

  // Web Share Target flow: Android often puts the link inside `text`.
  await page.goto(
    '/save?text=Check%20this%20out%20https%3A%2F%2Fexample.com%2Fshared-from-phone.&title=Shared%20Post',
  )
  await expect(page.getByRole('textbox', { name: 'Link' })).toHaveValue(
    'https://example.com/shared-from-phone',
  )
  await expect(page.getByText('Shared Post')).toBeVisible()
})
