import '@testing-library/jest-dom/vitest'
import { cleanup } from '@testing-library/react'
import { afterEach, vi } from 'vitest'
import { resetAntiforgeryToken } from '../api/client'

// Vitest runs without globals, so Testing Library can't register its own cleanup.
afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
  resetAntiforgeryToken()
})
