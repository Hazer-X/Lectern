import { registerSW } from 'virtual:pwa-register'

/** Registers the Workbox service worker when the browser supports it. */
export function registerServiceWorker(): void {
  if ('serviceWorker' in navigator) {
    registerSW({ immediate: true })
  }
}
