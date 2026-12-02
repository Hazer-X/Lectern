import type { RouteObject } from 'react-router'
import { NotFoundPage } from './components/NotFoundPage'
import { RouteError } from './components/RouteError'
import { LoginPage } from './features/auth/LoginPage'
import { RegisterPage } from './features/auth/RegisterPage'
import { SignedInLayout } from './features/auth/SignedInLayout'
import { LibraryPage } from './features/library/LibraryPage'
import { ReaderPage } from './features/reader/ReaderPage'
import { SavePage } from './features/save/SavePage'
import { SettingsPage } from './features/settings/SettingsPage'
import { TagsPage } from './features/tags/TagsPage'

export const routes: RouteObject[] = [
  {
    errorElement: <RouteError />,
    children: [
      { path: '/login', element: <LoginPage /> },
      { path: '/register', element: <RegisterPage /> },
      {
        element: <SignedInLayout />,
        children: [
          // Keyed by view, so switching views starts each list fresh.
          { index: true, element: <LibraryPage key="inbox" view="inbox" /> },
          { path: '/archive', element: <LibraryPage key="archive" view="archive" /> },
          { path: '/favorites', element: <LibraryPage key="favorites" view="favorites" /> },
          { path: '/articles/:id', element: <ReaderPage /> },
          { path: '/tags', element: <TagsPage /> },
          { path: '/settings', element: <SettingsPage /> },
          { path: '/save', element: <SavePage /> },
          { path: '*', element: <NotFoundPage /> },
        ],
      },
    ],
  },
]
