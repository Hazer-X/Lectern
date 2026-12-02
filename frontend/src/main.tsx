import { PersistQueryClientProvider } from '@tanstack/react-query-persist-client'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { createQueryClient } from './api/queryClient'
import App from './App'
import { applyStoredTheme } from './features/settings/theme'
import {
  createQueryPersister,
  offlineCacheMaxAge,
  shouldDehydrateMutation,
  shouldDehydrateQuery,
} from './pwa/offlineCache'
import { registerServiceWorker } from './pwa/register'
import { syncInitialOnlineStatus } from './pwa/useOnlineStatus'
import './index.css'

const root = document.getElementById('root')
if (!root) throw new Error('index.html is missing the #root element')

applyStoredTheme()
syncInitialOnlineStatus()
registerServiceWorker()

const queryClient = createQueryClient()
const persister = createQueryPersister()

createRoot(root).render(
  <StrictMode>
    <PersistQueryClientProvider
      client={queryClient}
      persistOptions={{
        persister,
        maxAge: offlineCacheMaxAge,
        buster: 'v1',
        dehydrateOptions: {
          shouldDehydrateQuery,
          shouldDehydrateMutation,
        },
      }}
      onSuccess={() => {
        void queryClient.resumePausedMutations()
      }}
    >
      <App />
    </PersistQueryClientProvider>
  </StrictMode>,
)
