import { defineConfig, devices } from '@playwright/test'

const port = 4173

export default defineConfig({
  testDir: './e2e',
  // Tests share one stateful local test server; run sequentially so resets never collide.
  workers: 1,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [['list'], ['html', { open: 'never' }]] : 'list',
  use: {
    baseURL: `http://127.0.0.1:${port}`,
    trace: 'on-first-retry',
  },
  webServer: {
    command: 'node e2e/testServer.mjs',
    url: `http://127.0.0.1:${port}/healthz`,
    reuseExistingServer: !process.env.CI,
    env: { PORT: String(port) },
  },
  projects: [
    {
      name: 'pwa',
      testMatch: /\/(pwa|offline)\.spec\.ts$/,
      use: { ...devices['Desktop Chrome'] },
    },
    {
      name: 'pixel',
      testMatch: /\/mobile\.spec\.ts$/,
      use: { ...devices['Pixel 7'] },
    },
    {
      name: 'iphone',
      testMatch: /\/mobile\.spec\.ts$/,
      use: { ...devices['iPhone 13'], defaultBrowserType: 'chromium' },
    },
  ],
})
