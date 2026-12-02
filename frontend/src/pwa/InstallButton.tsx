import { Download } from 'lucide-react'
import { focusRing } from '../components/styles'
import { useInstallPrompt } from './useInstallPrompt'

/** Shown only when the browser offers PWA installation. */
export function InstallButton() {
  const { canInstall, install } = useInstallPrompt()
  if (!canInstall) return null

  return (
    <button
      type="button"
      onClick={() => void install()}
      className={`inline-flex items-center gap-2 rounded-md p-2 text-sm font-medium text-muted hover:bg-subtle hover:text-ink md:w-full md:px-2 md:py-1.5 md:hover:bg-line ${focusRing}`}
      title="Install app"
    >
      <Download aria-hidden="true" className="size-5 md:size-4" />
      <span className="sr-only md:not-sr-only">Install app</span>
    </button>
  )
}
