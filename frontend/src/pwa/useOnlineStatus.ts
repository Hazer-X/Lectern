import { onlineManager } from '@tanstack/react-query'
import { useSyncExternalStore } from 'react'

const subscribe = (listener: () => void) => onlineManager.subscribe(listener)
const getSnapshot = () => onlineManager.isOnline()

/**
 * TanStack Query's onlineManager defaults to true until an offline event fires. Syncing once on boot ensures a
 * cold launch or reload while already offline shows the offline banner and pauses mutations right away.
 */
export function syncInitialOnlineStatus(): void {
  if (typeof navigator !== 'undefined' && !navigator.onLine) {
    onlineManager.setOnline(false)
  }
}

/** True while the browser reports network connectivity (stays in sync with TanStack Query's onlineManager). */
export function useOnlineStatus(): boolean {
  return useSyncExternalStore(subscribe, getSnapshot, () => true)
}
