import { useState, type FormEvent } from 'react'
import { Link } from 'react-router'
import { ErrorAlert } from '../../components/ErrorAlert'
import { primaryButtonClass, secondaryButtonClass } from '../../components/styles'
import { TextField } from '../../components/TextField'
import { maxTagNameLength, useDeleteTag, useRenameTag, useTags, type TagSummary } from './api'

/** All the user's tags: open one's articles, rename it or delete it. */
export function TagsPage() {
  const tags = useTags()

  return (
    <>
      <h1 className="text-2xl font-semibold">Tags</h1>
      {tags.isPending && <output className="mt-6 block">Loading…</output>}
      {tags.isError && (
        <div className="mt-6">
          <ErrorAlert error={tags.error} />
        </div>
      )}
      {tags.data?.length === 0 && (
        <p className="mt-6 text-slate-700">No tags yet. Add tags to an article from its card.</p>
      )}
      {tags.data && tags.data.length > 0 && (
        <ul className="mt-6 flex flex-col divide-y divide-slate-200">
          {tags.data.map((tag) => (
            <li key={tag.id} className="py-3">
              <TagRow tag={tag} />
            </li>
          ))}
        </ul>
      )}
    </>
  )
}

function TagRow({ tag }: { tag: TagSummary }) {
  const [renaming, setRenaming] = useState(false)
  const rename = useRenameTag()
  const remove = useDeleteTag()
  const articles = tag.articleCount === 1 ? '1 article' : `${tag.articleCount} articles`

  const submitRename = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    const name = String(new FormData(event.currentTarget).get('name')).trim()
    rename.mutate({ id: tag.id, name }, { onSuccess: () => setRenaming(false) })
  }

  const confirmDelete = () => {
    if (
      window.confirm(`Delete the tag “${tag.name}”? It comes off ${articles}; the articles stay.`)
    )
      remove.mutate(tag.id)
  }

  if (renaming) {
    return (
      <form onSubmit={submitRename} className="flex flex-col gap-3">
        {rename.isError && <ErrorAlert error={rename.error} />}
        <TextField
          label={`New name for “${tag.name}”`}
          name="name"
          defaultValue={tag.name}
          maxLength={maxTagNameLength}
          autoComplete="off"
          required
        />
        <div className="flex gap-2">
          <button type="submit" disabled={rename.isPending} className={primaryButtonClass}>
            Save name
          </button>
          <button
            type="button"
            onClick={() => {
              rename.reset()
              setRenaming(false)
            }}
            className={secondaryButtonClass}
          >
            Cancel
          </button>
        </div>
      </form>
    )
  }

  return (
    <div className="flex flex-col gap-2">
      {remove.isError && <ErrorAlert error={remove.error} />}
      <div className="flex flex-wrap items-center gap-3">
        <Link to={`/?tag=${tag.id}`} className="font-medium underline">
          {tag.name}
        </Link>
        <span className="text-sm text-slate-700">{articles}</span>
        <button
          type="button"
          onClick={() => setRenaming(true)}
          aria-label={`Rename “${tag.name}”`}
          className="text-sm underline"
        >
          Rename
        </button>
        <button
          type="button"
          onClick={confirmDelete}
          disabled={remove.isPending}
          aria-label={`Delete the tag “${tag.name}”`}
          className="text-sm underline"
        >
          Delete
        </button>
      </div>
    </div>
  )
}
