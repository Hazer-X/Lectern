import { onlineManager } from '@tanstack/react-query'
import '@testing-library/jest-dom/vitest'
import { cleanup } from '@testing-library/react'
import { afterEach, beforeEach, vi } from 'vitest'
import { resetAntiforgeryToken } from '../api/client'

// jsdom has no modal dialogs. Opening and closing is enough for tests; browsers add the focus trap and Esc.
HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
  this.open = true
}
HTMLDialogElement.prototype.close = function (this: HTMLDialogElement) {
  this.open = false
  this.dispatchEvent(new Event('close'))
}

// jsdom has no layout. The highlight toolbar places itself under the selection; "Go to" scrolls to a highlight.
Range.prototype.getBoundingClientRect = () => new DOMRect()
Element.prototype.scrollIntoView = () => {}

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
  onlineManager.setOnline(true)
  localStorage.clear()
  delete document.documentElement.dataset.theme
})
