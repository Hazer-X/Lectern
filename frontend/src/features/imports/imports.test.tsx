import { fireEvent, screen, waitFor } from '@testing-library/react'
import { describe, expect, test } from 'vitest'
import { fakeApi, json } from '../../test/fakeApi'
import { signedIn } from '../../test/fixtures'
import { renderApp } from '../../test/renderApp'
import { maxImportBytes, type ImportJob } from './api'

function importJob(overrides: Partial<ImportJob> = {}): ImportJob {
  return {
    id: 1,
    source: 'Pocket',
    status: 'Running',
    total: 2000,
    processed: 400,
    failed: 0,
    articlesReady: 0,
    articlesPending: 0,
    articlesFailed: 0,
    createdAt: '2026-12-02T10:00:00Z',
    ...overrides,
  }
}

describe('settings: import and export', () => {
  test('uploads an export file with source and anti-forgery token, then shows progress', async () => {
    let jobs: ImportJob[] = []
    const { calls } = fakeApi({
      ...signedIn,
      'GET /api/imports': () => json(200, jobs),
      'POST /api/imports': () => {
        const created = importJob({ status: 'Running', processed: 200, total: 1000 })
        jobs = [created]
        return json(202, created)
      },
    })
    renderApp('/settings')

    expect(await screen.findByRole('heading', { level: 1, name: 'Settings' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Settings' })).toHaveAttribute('aria-current', 'page')

    fireEvent.change(screen.getByLabelText('Import from'), { target: { value: 'Instapaper' } })
    const file = new File(['URL,Title\nhttps://example.com,One\n'], 'instapaper.csv', {
      type: 'text/csv',
    })
    fireEvent.change(screen.getByLabelText('Export file'), { target: { files: [file] } })
    fireEvent.click(screen.getByRole('button', { name: 'Start import' }))

    expect(await screen.findByText(/Importing… 200 of 1000 processed/)).toBeInTheDocument()
    expect(screen.getByRole('progressbar')).toHaveAttribute('value', '200')

    const upload = calls.find((c) => c.method === 'POST' && c.path === '/api/imports')
    expect(upload?.headers['X-XSRF-TOKEN']).toBe('test-antiforgery-token')
    expect(upload?.body).toBeInstanceOf(FormData)
    const sent = upload?.body as FormData
    expect(sent.get('source')).toBe('Instapaper')
    expect((sent.get('file') as File).name).toBe('instapaper.csv')
  })

  test('shows completed import counts including invalid links and fetch progress', async () => {
    fakeApi({
      ...signedIn,
      'GET /api/imports': () =>
        json(200, [
          importJob({
            status: 'Completed',
            total: 50,
            processed: 50,
            failed: 2,
            articlesReady: 30,
            articlesPending: 17,
            articlesFailed: 1,
          }),
        ]),
    })
    renderApp('/settings')

    expect(
      await screen.findByText(
        /Imported 50 of 50 links \(2 invalid\)\. Fetching: 30 ready, 17 pending, 1 failed\./,
      ),
    ).toBeInTheDocument()
    expect(screen.queryByRole('progressbar')).not.toBeInTheDocument()
  })

  test('rejects files over 10 MB before uploading', async () => {
    const { calls } = fakeApi(signedIn)
    renderApp('/settings')
    await screen.findByRole('heading', { level: 1, name: 'Settings' })

    const bigFile = new File(['x'], 'huge.csv', { type: 'text/csv' })
    Object.defineProperty(bigFile, 'size', { value: maxImportBytes + 1 })
    fireEvent.change(screen.getByLabelText('Export file'), { target: { files: [bigFile] } })

    expect(await screen.findByRole('alert')).toHaveTextContent('at most 10 MB')
    expect(calls.some((c) => c.method === 'POST' && c.path === '/api/imports')).toBe(false)
  })

  test('shows server validation errors when an upload is rejected', async () => {
    fakeApi({
      ...signedIn,
      'POST /api/imports': () =>
        json(400, {
          title: 'Invalid',
          errors: {
            file: ["This does not look like a Pocket CSV export (missing a 'url' column)."],
          },
        }),
    })
    renderApp('/settings')
    await screen.findByRole('heading', { level: 1, name: 'Settings' })

    const file = new File(['bad,header\n1,2'], 'bad.csv', { type: 'text/csv' })
    fireEvent.change(screen.getByLabelText('Export file'), { target: { files: [file] } })
    fireEvent.click(screen.getByRole('button', { name: 'Start import' }))

    expect(await screen.findByRole('alert')).toHaveTextContent("missing a 'url' column")
  })

  test('offers JSON, Markdown zip and CSV export download links', async () => {
    fakeApi(signedIn)
    renderApp('/settings')
    await screen.findByRole('heading', { level: 1, name: 'Settings' })

    const jsonLink = screen.getByRole('link', { name: 'Download JSON' })
    const mdLink = screen.getByRole('link', { name: 'Download Markdown (.zip)' })
    const csvLink = screen.getByRole('link', { name: 'Download CSV' })

    expect(jsonLink).toHaveAttribute('href', '/api/export?format=json')
    expect(jsonLink).toHaveAttribute('download', 'lectern-export.json')
    expect(mdLink).toHaveAttribute('href', '/api/export?format=markdown')
    expect(mdLink).toHaveAttribute('download', 'lectern-export.zip')
    expect(csvLink).toHaveAttribute('href', '/api/export?format=csv')
    expect(csvLink).toHaveAttribute('download', 'lectern-export.csv')
  })

  test('submitting without choosing a file shows a clear error', async () => {
    const { calls } = fakeApi(signedIn)
    renderApp('/settings')
    await screen.findByRole('heading', { level: 1, name: 'Settings' })

    fireEvent.click(screen.getByRole('button', { name: 'Start import' }))

    await waitFor(() =>
      expect(screen.getByRole('alert')).toHaveTextContent('Choose an export file to import.'),
    )
    expect(calls.some((c) => c.method === 'POST')).toBe(false)
  })
})
