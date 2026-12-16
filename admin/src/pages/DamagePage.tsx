import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'

import { errorMessage } from '../api/client'
import { getDamageReports } from '../api/endpoints'
import { DAMAGE_AREA_LABELS, DAMAGE_STATUS_LABELS, type DamageStatus } from '../api/types'
import { formatDateTime, formatPhone } from '../format'

const PAGE_SIZE = 25
const FILTERS: { value: DamageStatus | 'All'; label: string }[] = [
  { value: 'New', label: 'To review' },
  { value: 'Confirmed', label: 'Confirmed' },
  { value: 'Repaired', label: 'Repaired' },
  { value: 'Dismissed', label: 'Dismissed' },
  { value: 'All', label: 'All' },
]

/** Damage and dirt reported by customers, newest first. New ones wait for an operator's decision. */
export function DamagePage() {
  const [params, setParams] = useSearchParams()
  const navigate = useNavigate()
  const filter = (params.get('status') ?? 'New') as DamageStatus | 'All'
  const page = Number(params.get('page') ?? '1')

  const reports = useQuery({
    queryKey: ['damage', 'list', filter, page],
    queryFn: () => getDamageReports({ status: filter === 'All' ? undefined : filter, page, pageSize: PAGE_SIZE }),
    placeholderData: keepPreviousData,
  })

  const update = (next: Record<string, string | null>) => {
    const merged = new URLSearchParams(params)
    for (const [key, value] of Object.entries(next)) {
      if (value === null) merged.delete(key)
      else merged.set(key, value)
    }
    setParams(merged)
  }

  const totalPages = reports.data ? Math.max(1, Math.ceil(reports.data.totalCount / PAGE_SIZE)) : 1

  return (
    <div className="stack">
      <div className="row between">
        <h1>Damage reports</h1>
        {reports.data && <span className="muted small">{reports.data.totalCount} found</span>}
      </div>

      <div className="segmented" role="tablist" style={{ alignSelf: 'flex-start' }}>
        {FILTERS.map((f) => (
          <button
            key={f.value}
            role="tab"
            aria-selected={filter === f.value}
            className={filter === f.value ? 'active' : ''}
            onClick={() => update({ status: f.value, page: null })}>
            {f.label}
          </button>
        ))}
      </div>

      {reports.error && <p className="notice danger">{errorMessage(reports.error)}</p>}

      <div className="card flush">
        <table>
          <thead>
            <tr>
              <th>Reported</th>
              <th>Car</th>
              <th>Where</th>
              <th>Description</th>
              <th>By</th>
              <th>Status</th>
            </tr>
          </thead>
          <tbody>
            {reports.data?.items.map((d) => (
              <tr
                key={d.id}
                className="clickable"
                onClick={(e) => !(e.target as HTMLElement).closest('a') && navigate(`/damage/${d.id}`)}>
                <td>
                  <Link to={`/damage/${d.id}`}>{formatDateTime(d.createdAt)}</Link>
                  <div className="muted small">{d.foundAtInspection ? 'at inspection' : 'during a trip'}</div>
                </td>
                <td>
                  {d.carPlate}
                  <div className="muted small">{d.carModel}</div>
                </td>
                <td>{DAMAGE_AREA_LABELS[d.area]}</td>
                <td className="wrap-cell">
                  {d.description}
                  <div className="muted small">{d.photoCount} photo{d.photoCount === 1 ? '' : 's'}</div>
                </td>
                <td>
                  <Link to={`/users/${d.reporterId}`}>{d.reporterName ?? formatPhone(d.reporterPhone)}</Link>
                </td>
                <td>
                  <span className={`badge damage-${d.status}`}>{DAMAGE_STATUS_LABELS[d.status]}</span>
                </td>
              </tr>
            ))}
            {reports.data?.items.length === 0 && (
              <tr>
                <td colSpan={6} className="empty">
                  {filter === 'New' ? 'Nothing to review.' : 'No reports.'}
                </td>
              </tr>
            )}
            {reports.isPending && (
              <tr>
                <td colSpan={6} className="empty">
                  Loading…
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>

      {reports.data && totalPages > 1 && (
        <div className="row center">
          <button className="btn" disabled={page <= 1} onClick={() => update({ page: String(page - 1) })}>
            ← Previous
          </button>
          <span className="muted small">
            Page {page} of {totalPages}
          </span>
          <button className="btn" disabled={page >= totalPages} onClick={() => update({ page: String(page + 1) })}>
            Next →
          </button>
        </div>
      )}
    </div>
  )
}
