import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render } from '@testing-library/react'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { registerArticleMutations } from '../features/articles/api'
import { routes } from '../routes'

/** Renders the real app routes at `path`, with a fresh (or supplied) query cache. Combine with fakeApi(). */
export function renderApp(path: string, queryClient?: QueryClient) {
  const router = createMemoryRouter(routes, { initialEntries: [path] })
  const client = queryClient ?? new QueryClient({ defaultOptions: { queries: { retry: false } } })
  registerArticleMutations(client)
  render(
    <QueryClientProvider client={client}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  )
  return { router, queryClient: client }
}
