import { Link } from 'react-router'

export function LibraryPage() {
  return (
    <>
      <h1 className="text-2xl font-semibold">Your library</h1>
      <p className="mt-2 text-slate-700">Nothing saved yet.</p>
      <Link to="/save" className="mt-4 inline-block font-medium underline">
        Save a link
      </Link>
    </>
  )
}
