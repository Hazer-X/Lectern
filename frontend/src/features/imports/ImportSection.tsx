import { useQueryClient } from '@tanstack/react-query'
import { Upload } from 'lucide-react'
import { useEffect, useId, useRef, useState, type FormEvent } from 'react'
import { ErrorAlert } from '../../components/ErrorAlert'
import { inputClass, primaryButtonClass } from '../../components/styles'
import { articleKeys } from '../articles/cache'
import { refreshTags } from '../tags/api'
import {
  isImporting,
  maxImportBytes,
  useImportJobs,
  useStartImport,
  type ImportJob,
  type ImportSource,
} from './api'

interface SourceOption {
  label: string
  hint: string
  accept: string
}

const sourceOptions: Record<ImportSource, SourceOption> = {
  Pocket: {
    label: 'Pocket',
    hint: 'Upload part_000000.csv or ril_export.html from your Pocket export.',
    accept: '.csv,.html,.htm,text/csv,text/html',
  },
  Instapaper: {
    label: 'Instapaper',
    hint: 'Upload instapaper-export.csv from Instapaper.',
    accept: '.csv,text/csv',
  },
  Omnivore: {
    label: 'Omnivore',
    hint: 'Upload your Omnivore export .zip or a metadata JSON file.',
    accept: '.zip,.json,application/zip,application/json',
  },
  UrlList: {
    label: 'URL list',
    hint: 'Upload a plain text file with one link per line.',
    accept: '.txt,text/plain',
  },
  Lectern: {
    label: 'Lectern backup',
    hint: 'Upload a Lectern .json or .csv export to restore your library.',
    accept: '.json,.csv,application/json,text/csv',
  },
}

const sourceList = Object.keys(sourceOptions) as ImportSource[]

/** Upload an export from another read-later service and watch batched import and fetch progress. */
export function ImportSection() {
  const [source, setSource] = useState<ImportSource>('Pocket')
  const [file, setFile] = useState<File | null>(null)
  const [clientError, setClientError] = useState<string | null>(null)
  const fileInputRef = useRef<HTMLInputElement>(null)
  const sourceId = useId()
  const fileId = useId()
  const hintId = useId()

  const startImport = useStartImport()
  const jobs = useImportJobs()
  const queryClient = useQueryClient()
  const hadActive = useRef(false)

  // Refresh the library and tags once an active import finishes queuing its articles.
  useEffect(() => {
    const active = jobs.data?.some(isImporting) ?? false
    if (hadActive.current && !active) {
      void queryClient.invalidateQueries({ queryKey: articleKeys.all })
      refreshTags(queryClient)
    }
    hadActive.current = active
  }, [jobs.data, queryClient])

  const selectedOption = sourceOptions[source]

  const onFileChange = (next: File | null) => {
    setClientError(null)
    startImport.reset()
    if (next && next.size > maxImportBytes) {
      setFile(null)
      setClientError('Import files can be at most 10 MB.')
      return
    }
    setFile(next)
  }

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (!file) {
      setClientError('Choose an export file to import.')
      return
    }
    setClientError(null)
    startImport.mutate(
      { source, file },
      {
        onSuccess: () => {
          setFile(null)
          if (fileInputRef.current) fileInputRef.current.value = ''
        },
      },
    )
  }

  return (
    <section aria-labelledby="import-heading" className="mt-8">
      <h2 id="import-heading" className="text-lg font-semibold">
        Import
      </h2>
      <p className="mt-1 text-sm text-muted">
        Bring in links from Pocket, Instapaper, Omnivore, a URL list or a Lectern backup. Saved
        dates, archive state, favorites and tags are preserved.
      </p>

      <form
        onSubmit={submit}
        className="mt-4 flex flex-col gap-4 rounded-lg border border-line p-4"
      >
        {clientError && <ErrorAlert error={clientError} />}
        {startImport.isError && <ErrorAlert error={startImport.error} />}

        <div className="flex flex-col gap-1">
          <label htmlFor={sourceId} className="text-sm font-medium">
            Import from
          </label>
          <select
            id={sourceId}
            value={source}
            onChange={(event) => {
              setSource(event.target.value as ImportSource)
              setClientError(null)
              startImport.reset()
            }}
            className={inputClass}
          >
            {sourceList.map((key) => (
              <option key={key} value={key}>
                {sourceOptions[key].label}
              </option>
            ))}
          </select>
        </div>

        <div className="flex flex-col gap-1">
          <label htmlFor={fileId} className="text-sm font-medium">
            Export file
          </label>
          <input
            ref={fileInputRef}
            id={fileId}
            type="file"
            accept={selectedOption.accept}
            aria-describedby={hintId}
            onChange={(event) => onFileChange(event.currentTarget.files?.[0] ?? null)}
            className={`${inputClass} file:mr-3 file:rounded file:border-0 file:bg-subtle file:px-3 file:py-1 file:text-sm file:font-medium`}
          />
          <p id={hintId} className="text-xs text-muted">
            {selectedOption.hint} Maximum size: 10 MB.
          </p>
        </div>

        <div>
          <button type="submit" disabled={startImport.isPending} className={primaryButtonClass}>
            <Upload aria-hidden="true" className="size-4" />
            {startImport.isPending ? 'Uploading…' : 'Start import'}
          </button>
        </div>
      </form>

      {jobs.isError && (
        <div className="mt-4">
          <ErrorAlert error={jobs.error} />
        </div>
      )}

      {jobs.data && jobs.data.length > 0 && (
        <div className="mt-6">
          <h3 className="text-sm font-semibold text-muted">Recent imports</h3>
          <ul className="mt-2 flex flex-col divide-y divide-line rounded-lg border border-line">
            {jobs.data.map((job) => (
              <li key={job.id} className="p-3">
                <ImportJobRow job={job} />
              </li>
            ))}
          </ul>
        </div>
      )}
    </section>
  )
}

function ImportJobRow({ job }: { job: ImportJob }) {
  const active = isImporting(job)
  const queuedTotal = job.articlesReady + job.articlesPending + job.articlesFailed

  return (
    <div className="flex flex-col gap-2">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <span className="font-medium">{sourceOptions[job.source].label}</span>
        <span className="text-xs text-muted">{new Date(job.createdAt).toLocaleString()}</span>
      </div>

      {active && (
        <progress
          value={job.processed}
          max={Math.max(job.total, 1)}
          className="h-2 w-full overflow-hidden rounded-full accent-accent"
        />
      )}

      <output className="text-sm text-muted">
        {job.status === 'Pending' && `Queued ${job.total} links…`}
        {job.status === 'Running' &&
          `Importing… ${job.processed} of ${job.total} processed${job.failed > 0 ? ` (${job.failed} invalid)` : ''}.`}
        {job.status === 'Completed' && (
          <>
            Imported {job.processed} of {job.total} links
            {job.failed > 0 ? ` (${job.failed} invalid)` : ''}.
            {queuedTotal > 0 &&
              ` Fetching: ${job.articlesReady} ready, ${job.articlesPending} pending, ${job.articlesFailed} failed.`}
          </>
        )}
        {job.status === 'Failed' && `Import failed after ${job.processed} of ${job.total} links.`}
      </output>
    </div>
  )
}
