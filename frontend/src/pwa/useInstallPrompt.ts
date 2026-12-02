import { useCallback, useEffect, useState } from 'react'

/** Non-standard Chromium event fired when a PWA meets installability criteria. */
export interface BeforeInstallPromptEvent extends Event {
  prompt(): Promise<void>
  readonly userChoice: Promise<{ outcome: 'accepted' | 'dismissed' }>
}

/** Captures the browser's deferred install prompt so the app can offer its own "Install app" button. */
export function useInstallPrompt() {
  const [deferred, setDeferred] = useState<BeforeInstallPromptEvent | null>(null)

  useEffect(() => {
    const onBeforeInstallPrompt = (event: Event) => {
      event.preventDefault()
      setDeferred(event as BeforeInstallPromptEvent)
    }
    const onAppInstalled = () => setDeferred(null)

    window.addEventListener('beforeinstallprompt', onBeforeInstallPrompt)
    window.addEventListener('appinstalled', onAppInstalled)
    return () => {
      window.removeEventListener('beforeinstallprompt', onBeforeInstallPrompt)
      window.removeEventListener('appinstalled', onAppInstalled)
    }
  }, [])

  const install = useCallback(async () => {
    if (!deferred) return
    const promptEvent = deferred
    // A deferred prompt can only be shown once.
    setDeferred(null)
    await promptEvent.prompt()
    await promptEvent.userChoice
  }, [deferred])

  return { canInstall: deferred !== null, install }
}
