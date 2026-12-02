import { WifiOff } from 'lucide-react'
import { useOnlineStatus } from './useOnlineStatus'

/** Announces offline state in a live region and explains that changes will sync once connectivity returns. */
export function OfflineBanner() {
  const online = useOnlineStatus()
  return (
    <output className={online ? 'sr-only' : 'mb-6 block'}>
      {!online && (
        <span className="flex items-center gap-2 rounded-md border border-line bg-subtle px-3 py-2 text-sm text-ink">
          <WifiOff aria-hidden="true" className="size-4 shrink-0 text-muted" />
          <span>
            You are offline. Saved articles remain readable, and changes will sync when you
            reconnect.
          </span>
        </span>
      )}
    </output>
  )
}
