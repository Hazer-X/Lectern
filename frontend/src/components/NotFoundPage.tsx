import { Link } from 'react-router'

export function NotFoundPage() {
  return (
    <>
      <h1 className="text-2xl font-semibold">Page not found</h1>
      <p className="mt-2 text-slate-700">There is nothing at this address.</p>
      <Link to="/" className="mt-4 inline-block font-medium underline">
        Go to your inbox
      </Link>
    </>
  )
}
