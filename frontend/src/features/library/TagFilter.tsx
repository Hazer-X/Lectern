import { useId } from 'react'
import { inputClass } from '../../components/styles'
import { useTags } from '../tags/api'

/** Picks one tag to filter by. Hidden until the user has tags. */
export function TagFilter({
  value,
  onChange,
}: {
  value: number | undefined
  onChange: (tag: string) => void
}) {
  const id = useId()
  const tags = useTags()
  if (!tags.data?.length) return null

  return (
    <div className="flex flex-col gap-1">
      <label htmlFor={id} className="font-medium">
        Tag
      </label>
      <select
        id={id}
        value={value ?? ''}
        onChange={(event) => onChange(event.target.value)}
        className={inputClass}
      >
        <option value="">All tags</option>
        {tags.data.map((tag) => (
          <option key={tag.id} value={tag.id}>
            {tag.name} ({tag.articleCount})
          </option>
        ))}
      </select>
    </div>
  )
}
