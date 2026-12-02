import { useState, type FormEvent } from 'react'
import { ErrorAlert } from '../../components/ErrorAlert'
import { primaryButtonClass, secondaryButtonClass } from '../../components/styles'
import { TextField } from '../../components/TextField'
import { articleName, useSetArticleTags, type ArticleSummary } from '../articles/api'
import { maxTagNameLength, useCreateTag, useTags } from './api'

/**
 * Picks an article's tags from the user's tags (checkboxes), with a field to create a new one, which is then
 * ticked. Nothing changes on the server until "Save tags".
 */
export function TagEditor({ article, onDone }: { article: ArticleSummary; onDone: () => void }) {
  const tags = useTags()
  const createTag = useCreateTag()
  const setTags = useSetArticleTags()
  const [selected, setSelected] = useState(() => new Set(article.tags.map((tag) => tag.id)))
  const name = articleName(article)

  const toggle = (id: number) =>
    setSelected((current) => {
      const next = new Set(current)
      if (!next.delete(id)) next.add(id)
      return next
    })

  const addTag = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    const form = event.currentTarget
    createTag.mutate(String(new FormData(form).get('name')).trim(), {
      onSuccess: (tag) => {
        setSelected((current) => new Set(current).add(tag.id))
        form.reset()
      },
    })
  }

  const save = () =>
    setTags.mutate({ id: article.id, tagIds: [...selected] }, { onSuccess: () => onDone() })

  const error = createTag.error ?? setTags.error

  return (
    <div className="flex flex-col gap-4 rounded border border-slate-300 p-4">
      {error && <ErrorAlert error={error} />}
      <fieldset>
        <legend className="font-medium">Tags for “{name}”</legend>
        {tags.data?.length ? (
          <ul className="mt-2 flex flex-wrap gap-x-4 gap-y-2">
            {tags.data.map((tag) => (
              <li key={tag.id}>
                <label className="flex items-center gap-2">
                  <input
                    type="checkbox"
                    checked={selected.has(tag.id)}
                    onChange={() => toggle(tag.id)}
                    className="size-4"
                  />
                  {tag.name}
                </label>
              </li>
            ))}
          </ul>
        ) : (
          <p className="mt-2 text-slate-700">No tags yet. Create one below.</p>
        )}
      </fieldset>
      <form onSubmit={addTag} className="flex items-end gap-2">
        <TextField
          label="New tag"
          name="name"
          maxLength={maxTagNameLength}
          autoComplete="off"
          required
        />
        <button type="submit" disabled={createTag.isPending} className={secondaryButtonClass}>
          Add tag
        </button>
      </form>
      <div className="flex gap-2">
        <button
          type="button"
          onClick={save}
          disabled={setTags.isPending}
          className={primaryButtonClass}
        >
          {setTags.isPending ? 'Saving…' : 'Save tags'}
        </button>
        <button type="button" onClick={onDone} className={secondaryButtonClass}>
          Cancel
        </button>
      </div>
    </div>
  )
}
