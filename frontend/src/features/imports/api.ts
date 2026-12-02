import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../../api/client'
import type { Schemas } from '../../api/types'
import { articleKeys } from '../articles/cache'
import { refreshTags } from '../tags/api'

export type ImportJob = Schemas['ImportJobResponse']
export type ImportSource = Schemas['ImportSource']
export type ImportStatus = Schemas['ImportStatus']

/** Matches the server's 10 MB upload limit so oversized files fail immediately on the client. */
export const maxImportBytes = 10 * 1024 * 1024

export const importKeys = {
  all: ['imports'] as const,
}

const activePollInterval = 1500
const fetchPollInterval = 3000

export function isImporting(job: ImportJob): boolean {
  return job.status === 'Pending' || job.status === 'Running'
}

function pollDelay(jobs: ImportJob[] | undefined): number | false {
  if (!jobs) return false
  if (jobs.some(isImporting)) return activePollInterval
  if (jobs.some((job) => job.status === 'Completed' && job.articlesPending > 0))
    return fetchPollInterval
  return false
}

/** Recent imports for the signed-in user, polled while any job is importing or its articles are fetching. */
export function useImportJobs() {
  return useQuery({
    queryKey: importKeys.all,
    queryFn: () => api<ImportJob[]>('/api/imports'),
    refetchInterval: (query) => pollDelay(query.state.data),
  })
}

export function useStartImport() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ source, file }: { source: ImportSource; file: File }) => {
      const form = new FormData()
      form.append('source', source)
      form.append('file', file)
      return api<ImportJob>('/api/imports', { method: 'POST', body: form })
    },
    onSuccess: (created) => {
      queryClient.setQueryData<ImportJob[]>(importKeys.all, (previous) =>
        previous ? [created, ...previous.filter((j) => j.id !== created.id)] : [created],
      )
      void queryClient.invalidateQueries({ queryKey: importKeys.all })
      void queryClient.invalidateQueries({ queryKey: articleKeys.all })
      refreshTags(queryClient)
    },
  })
}
