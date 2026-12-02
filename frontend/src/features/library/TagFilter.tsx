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
    <div>
      {/* The first option, "All tags", says what the list is for. */}
      <label htmlFor={id} className="sr-only">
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
