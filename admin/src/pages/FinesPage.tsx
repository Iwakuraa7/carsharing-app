import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useSearchParams } from 'react-router-dom'

import { errorMessage } from '../api/client'
import { getFines } from '../api/endpoints'
import type { FineStatus } from '../api/types'
import { FinesTable } from '../components/Fines'

const PAGE_SIZE = 25
const FILTERS: { value: FineStatus | 'All'; label: string }[] = [
  { value: 'All', label: 'All' },
  { value: 'Unpaid', label: 'Unpaid' },
  { value: 'Paid', label: 'Paid' },
  { value: 'Cancelled', label: 'Cancelled' },
]

/** All fines. New ones are issued from a customer, a rental or a damage report. */
export function FinesPage() {
  const [params, setParams] = useSearchParams()
  const filter = (params.get('status') ?? 'All') as FineStatus | 'All'
  const page = Number(params.get('page') ?? '1')

  const fines = useQuery({
    queryKey: ['fines', filter, page],
    queryFn: () => getFines({ status: filter === 'All' ? undefined : filter, page, pageSize: PAGE_SIZE }),
    placeholderData: keepPreviousData,
  })

  const totalPages = fines.data ? Math.max(1, Math.ceil(fines.data.totalCount / PAGE_SIZE)) : 1
  const go = (next: Record<string, string>) => setParams({ status: filter, page: String(page), ...next })

  return (
    <div className="stack">
      <div className="row between">
        <h1>Fines</h1>
        {fines.data && <span className="muted small">{fines.data.totalCount} found</span>}
      </div>
      <p className="muted small">
        To fine someone, open their customer page, the rental, or a damage report.
      </p>

      <div className="segmented" role="tablist" style={{ alignSelf: 'flex-start' }}>
        {FILTERS.map((f) => (
          <button
            key={f.value}
            role="tab"
            aria-selected={filter === f.value}
            className={filter === f.value ? 'active' : ''}
            onClick={() => go({ status: f.value, page: '1' })}>
            {f.label}
          </button>
        ))}
      </div>

      {fines.error && <p className="notice danger">{errorMessage(fines.error)}</p>}
      {fines.isPending ? <p className="muted">Loading…</p> : <FinesTable fines={fines.data?.items ?? []} />}

      {fines.data && totalPages > 1 && (
        <div className="row center">
          <button className="btn" disabled={page <= 1} onClick={() => go({ page: String(page - 1) })}>
            ← Previous
          </button>
          <span className="muted small">
            Page {page} of {totalPages}
          </span>
          <button className="btn" disabled={page >= totalPages} onClick={() => go({ page: String(page + 1) })}>
            Next →
          </button>
        </div>
      )}
    </div>
  )
}
