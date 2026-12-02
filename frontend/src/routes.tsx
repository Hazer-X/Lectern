import type { RouteObject } from 'react-router'
import { LoginPage } from './features/auth/LoginPage'
import { RegisterPage } from './features/auth/RegisterPage'
import { SignedInLayout } from './features/auth/SignedInLayout'
import { LibraryPage } from './features/library/LibraryPage'
import { SavePage } from './features/save/SavePage'

export const routes: RouteObject[] = [
  { path: '/login', element: <LoginPage /> },
  { path: '/register', element: <RegisterPage /> },
  {
    element: <SignedInLayout />,
    children: [
      { index: true, element: <LibraryPage /> },
      { path: '/save', element: <SavePage /> },
    ],
  },
]
