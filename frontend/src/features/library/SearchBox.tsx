import { useId, type FormEvent } from 'react'
import { inputClass, secondaryButtonClass } from '../../components/styles'

/** Searches on submit (Enter or the button), not on every keystroke. */
export function SearchBox({ value, onSearch }: { value: string; onSearch: (q: string) => void }) {
  const id = useId()

  const handleSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    onSearch(String(new FormData(event.currentTarget).get('q')).trim())
  }

  return (
    <search>
      <form onSubmit={handleSubmit} className="flex items-end gap-2">
        <div className="flex flex-col gap-1">
          <label htmlFor={id} className="font-medium">
            Search
          </label>
          <input
            id={id}
            key={value}
            type="search"
            name="q"
            defaultValue={value}
            maxLength={200}
            className={inputClass}
          />
        </div>
        <button type="submit" className={secondaryButtonClass}>
          Search
        </button>
        {value && (
          <button type="button" onClick={() => onSearch('')} className="px-2 py-2 underline">
            Clear search
          </button>
        )}
      </form>
    </search>
  )
}
