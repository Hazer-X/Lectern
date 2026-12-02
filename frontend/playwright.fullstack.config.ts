import { defineConfig, devices } from '@playwright/test'

export default defineConfig({
  testDir: './e2e',
  testMatch: /\/fullstack\.spec\.ts$/,
  workers: 1,
  timeout: 60_000,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [['list'], ['html', { open: 'never' }]] : 'list',
  use: {
    baseURL: process.env.E2E_BASE_URL ?? 'http://127.0.0.1:18080',
    acceptDownloads: true,
    trace: 'on-first-retry',
  },
  projects: [
    {
      name: 'fullstack',
      use: { ...devices['Desktop Chrome'] },
    },
  ],
})
