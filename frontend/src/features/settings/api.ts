import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useRef, useState } from 'react'
import { api } from '../../api/client'
import type { Schemas } from '../../api/types'

export type ReaderSettings = Schemas['ReaderSettings']
export type ReaderTheme = Schemas['ReaderTheme']
export type ReaderFont = Schemas['ReaderFont']

/** The server's defaults. The article text uses them until the settings have loaded (or when they can't be). */
export const defaultSettings: ReaderSettings = {
  theme: 'System',
  fontFamily: 'Serif',
  fontSize: 18,
  lineWidth: 70,
}

/** Ranges the server accepts. */
export const readerLimits = {
  fontSize: { min: 14, max: 32 },
  lineWidth: { min: 45, max: 90 },
} as const

export const settingsKey = ['settings'] as const

/** Waiting this long after the last change saves one request per slider drag instead of one per step. */
export const settingsSaveDelay = 500

/** The signed-in user's reader settings. They only change through this app, so they never go stale on their own. */
export function useReaderSettings(enabled = true) {
  return useQuery({
    queryKey: settingsKey,
    queryFn: () => api<ReaderSettings>('/api/settings'),
    staleTime: Infinity,
    enabled,
  })
}

/**
 * Changes show at once; the save follows once they pause, and a waiting save is sent when the component unmounts.
 * If the server refuses, the settings are reloaded from it and `problem` says why. Only for loaded settings: every
 * save sends all of them.
 */
export function useChangeSettings() {
  const queryClient = useQueryClient()
  const [problem, setProblem] = useState<unknown>(null)
  const pending = useRef<ReaderSettings | null>(null)
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined)

  const flush = useCallback(() => {
    clearTimeout(timer.current)
    const settings = pending.current
    if (!settings) return
    pending.current = null
    api<ReaderSettings>('/api/settings', {
      method: 'PUT',
      body: settings satisfies Schemas['SaveSettingsRequest'],
    }).then(
      () => setProblem(null),
      (error: unknown) => {
        setProblem(error)
        void queryClient.invalidateQueries({ queryKey: settingsKey })
      },
    )
  }, [queryClient])

  useEffect(() => flush, [flush])

  const change = (changes: Partial<ReaderSettings>) => {
    // Read from the cache, not a render: several changes can arrive before the component sees the first.
    const current = queryClient.getQueryData<ReaderSettings>(settingsKey)
    if (!current) throw new Error('Reader settings must be loaded before they can be changed.')
    const next = { ...current, ...changes }
    queryClient.setQueryData(settingsKey, next)
    pending.current = next
    clearTimeout(timer.current)
    timer.current = setTimeout(flush, settingsSaveDelay)
  }

  return { change, problem }
}
