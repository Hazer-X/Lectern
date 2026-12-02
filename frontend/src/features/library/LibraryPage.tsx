import { useRef } from 'react'
import { useSearchParams } from 'react-router'
import { useKeyboardShortcuts } from '../../components/useKeyboardShortcuts'
import type { ArticleFilters, ArticleView } from '../articles/cache'
import { ArticleList } from './ArticleList'
import { SearchBox } from './SearchBox'
import { TagFilter } from './TagFilter'

const titles: Record<ArticleView, string> = {
  inbox: 'Inbox',
  archive: 'Archive',
  favorites: 'Favorites',
}

/** One view of the library. Search and tag live in the URL, so they survive reloads and work with Back. */
export function LibraryPage({ view }: { view: ArticleView }) {
  const [params, setParams] = useSearchParams()
  const searchInput = useRef<HTMLInputElement>(null)
  useKeyboardShortcuts({ '/': () => searchInput.current?.focus() })
  const tagParam = params.get('tag')
  const filters: ArticleFilters = {
    view,
    q: params.get('q') || undefined,
    tag: tagParam && /^\d+$/.test(tagParam) ? Number(tagParam) : undefined,
  }

  const setParam = (name: 'q' | 'tag', value: string) =>
    setParams((current) => {
      const next = new URLSearchParams(current)
      if (value) next.set(name, value)
      else next.delete(name)
      return next
    })

  return (
    <>
      <h1 className="text-2xl font-semibold tracking-tight">{titles[view]}</h1>
      <div className="mt-4 flex flex-wrap items-center gap-2">
        <SearchBox
          value={filters.q ?? ''}
          onSearch={(q) => setParam('q', q)}
          inputRef={searchInput}
        />
        <TagFilter value={filters.tag} onChange={(tag) => setParam('tag', tag)} />
      </div>
      <ArticleList filters={filters} />
    </>
  )
}
