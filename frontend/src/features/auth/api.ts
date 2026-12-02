import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError, api, resetAntiforgeryToken } from '../../api/client'
import type { Schemas } from '../../api/types'
import { clearOfflineData } from '../../pwa/offlineCache'

export type User = Schemas['UserResponse']

/** `oidc` is null unless the server has single sign-on configured. */
export type AuthOptions = Schemas['AuthOptionsResponse']

export interface Credentials {
  userName: string
  password: string
}

const meKey = ['auth', 'me'] as const
const optionsKey = ['auth', 'options'] as const

/** The signed-in user, or null when signed out. */
export function useMe() {
  return useQuery({
    queryKey: meKey,
    queryFn: () =>
      api<User>('/api/auth/me').catch((error: unknown) => {
        if (error instanceof ApiError && error.status === 401) return null
        throw error
      }),
  })
}

export function useAuthOptions() {
  return useQuery({ queryKey: optionsKey, queryFn: () => api<AuthOptions>('/api/auth/options') })
}

/** Shared by login and register: both answer with the now signed-in user. */
function useSignIn(path: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: Credentials & { rememberMe?: boolean }) =>
      api<User>(path, { method: 'POST', body }),
    onSuccess: async (user) => {
      resetAntiforgeryToken()
      // A previous session may have expired without a logout; nothing cached for it may leak into this one.
      queryClient.clear()
      await clearOfflineData()
      queryClient.setQueryData(meKey, user)
    },
  })
}

export const useLogin = () => useSignIn('/api/auth/login')
export const useRegister = () => useSignIn('/api/auth/register')

export function useLogout() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: () => api<void>('/api/auth/logout', { method: 'POST' }),
    onSuccess: async () => {
      resetAntiforgeryToken()
      // Drop everything cached for this user before anyone else signs in on this device.
      queryClient.clear()
      await clearOfflineData()
      queryClient.setQueryData(meKey, null)
    },
  })
}

/** Only same-site paths, so a crafted ?returnTo=//evil.example can't send people elsewhere after sign-in. */
export function safeReturnTo(value: string | null): string {
  return value?.startsWith('/') && !value.startsWith('//') && !value.startsWith('/\\') ? value : '/'
}
