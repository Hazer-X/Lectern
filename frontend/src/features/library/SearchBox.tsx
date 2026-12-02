import { Search } from 'lucide-react'
import { useId, type FormEvent, type Ref } from 'react'
import { inputClass, secondaryButtonClass } from '../../components/styles'

interface SearchBoxProps {
  value: string
  onSearch: (q: string) => void
  /** For the "/" shortcut, which focuses the field. */
  inputRef: Ref<HTMLInputElement>
}

/** Searches on submit (Enter or the button), not on every keystroke. */
export function SearchBox({ value, onSearch, inputRef }: SearchBoxProps) {
  const id = useId()

  const handleSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    onSearch(String(new FormData(event.currentTarget).get('q')).trim())
  }

  return (
    <search className="min-w-0 flex-1">
      <form onSubmit={handleSubmit} className="flex items-center gap-2">
        <div className="relative min-w-0 flex-1">
          <label htmlFor={id} className="sr-only">
            Search
          </label>
          <Search
            aria-hidden="true"
            className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted"
          />
          <input
            ref={inputRef}
            id={id}
            key={value}
            type="search"
            name="q"
            defaultValue={value}
            maxLength={200}
            placeholder="Search your library"
            aria-keyshortcuts="/"
            className={`${inputClass} w-full pl-9`}
          />
        </div>
        <button type="submit" className={secondaryButtonClass}>
          Search
        </button>
        {value && (
          <button
            type="button"
            onClick={() => onSearch('')}
            className="px-2 py-2 text-sm underline"
          >
            Clear search
          </button>
        )}
      </form>
    </search>
  )
}
