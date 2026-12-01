import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vitest/config'

// In development the SPA runs on Vite and forwards API calls to Lectern.Api (same origin for cookies).
const apiUrl = 'http://localhost:5080'

export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    proxy: {
      '/api': apiUrl,
      '/healthz': apiUrl,
      // Single sign-on callback from the identity provider.
      '/signin-oidc': apiUrl,
    },
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
  },
})
