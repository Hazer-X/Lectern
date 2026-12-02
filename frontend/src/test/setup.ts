import '@testing-library/jest-dom/vitest'
import { cleanup } from '@testing-library/react'
import { afterEach, beforeEach, vi } from 'vitest'
import { resetAntiforgeryToken } from '../api/client'

// jsdom has no layout, so it doesn't implement scrolling; the reader scrolls on open.
beforeEach(() => {
  vi.spyOn(window, 'scrollTo').mockImplementation(() => {})
})

// Vitest runs without globals, so Testing Library can't register its own cleanup.
afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  resetAntiforgeryToken()
  localStorage.clear()
  delete document.documentElement.dataset.theme
})
