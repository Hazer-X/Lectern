import { useEffect } from 'react'
import { useReaderSettings, type ReaderTheme } from './api'

const storageKey = 'lectern.theme'
const themes: readonly ReaderTheme[] = ['System', 'Light', 'Dark', 'Sepia']

/** Sets the theme on <html> (index.css reads data-theme) and remembers it for the next page load. */
export function applyTheme(theme: ReaderTheme): void {
  document.documentElement.dataset.theme = theme.toLowerCase()
  try {
    localStorage.setItem(storageKey, theme)
  } catch {
    // Storage can be blocked (privacy settings); the theme then only applies once the settings load.
  }
}

/** Called before the first render, so a reload doesn't flash the system theme while the settings load. */
export function applyStoredTheme(): void {
  let stored: string | null = null
  try {
    stored = localStorage.getItem(storageKey)
  } catch {
    return
  }
  const theme = themes.find((t) => t === stored)
  if (theme) document.documentElement.dataset.theme = theme.toLowerCase()
}

/** Keeps the page in the signed-in user's theme. */
export function useReaderTheme(signedIn: boolean): void {
  const theme = useReaderSettings(signedIn).data?.theme
  useEffect(() => {
    if (theme) applyTheme(theme)
  }, [theme])
}
