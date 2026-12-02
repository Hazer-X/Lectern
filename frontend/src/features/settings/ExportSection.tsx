import { Download } from 'lucide-react'
import { secondaryButtonClass } from '../../components/styles'

const exportFormats = [
  {
    format: 'json',
    label: 'Download JSON',
    fileName: 'lectern-export.json',
    description:
      'Complete backup of articles, metadata, tags, highlights and notes. Can be re-imported into Lectern.',
  },
  {
    format: 'markdown',
    label: 'Download Markdown (.zip)',
    fileName: 'lectern-export.zip',
    description: 'One Markdown file per article with body text, highlights and notes.',
  },
  {
    format: 'csv',
    label: 'Download CSV',
    fileName: 'lectern-export.csv',
    description: 'Spreadsheet-friendly table of links, dates, tags and highlights.',
  },
] as const

/** Streams the user's library straight from the server as a file download. */
export function ExportSection() {
  return (
    <section aria-labelledby="export-heading" className="mt-10 border-t border-line pt-8">
      <h2 id="export-heading" className="text-lg font-semibold">
        Export
      </h2>
      <p className="mt-1 text-sm text-muted">
        Download your articles, tags, highlights and notes at any time.
      </p>
      <ul className="mt-4 flex flex-col gap-3">
        {exportFormats.map((item) => (
          <li
            key={item.format}
            className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-line p-4"
          >
            <p className="min-w-0 flex-1 text-sm text-muted">{item.description}</p>
            <a
              href={`/api/export?format=${item.format}`}
              download={item.fileName}
              className={secondaryButtonClass}
            >
              <Download aria-hidden="true" className="size-4" />
              {item.label}
            </a>
          </li>
        ))}
      </ul>
    </section>
  )
}
