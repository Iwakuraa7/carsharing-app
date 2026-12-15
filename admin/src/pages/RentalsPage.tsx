import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router-dom'

import { errorMessage } from '../api/client'
import { endRental, getRentals } from '../api/endpoints'
import { CANCELLATION_LABELS, RENTAL_STATUS_LABELS, type AdminRental, type RentalFilter } from '../api/types'
import { formatDateTime, formatDuration, formatPhone, formatSom } from '../format'

const PAGE_SIZE = 25
const FILTERS: { value: RentalFilter; label: string }[] = [
  { value: 'Active', label: 'Active now' },
  { value: 'Completed', label: 'Completed' },
  { value: 'Cancelled', label: 'Cancelled' },
  { value: 'All', label: 'All' },
]

/** Rentals: what's happening right now, and the history. Operators can end a stuck rental. */
export function RentalsPage() {
  const [params, setParams] = useSearchParams()
  const filter = (params.get('filter') ?? 'Active') as RentalFilter
  const page = Number(params.get('page') ?? '1')
  const queryClient = useQueryClient()

  const rentals = useQuery({
    queryKey: ['rentals', filter, page],
    queryFn: () => getRentals(filter, page, PAGE_SIZE),
    placeholderData: keepPreviousData,
    refetchInterval: filter === 'Active' ? 5_000 : false,
  })

  const end = useMutation({
    mutationFn: endRental,
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['rentals'] })
      queryClient.invalidateQueries({ queryKey: ['fleet'] })
    },
  })

  const onEnd = (rental: AdminRental) => {
    const what = rental.status === 'Reserved' || rental.status === 'Inspection' ? 'cancel this booking' : 'end this trip'
    if (window.confirm(`${formatPhone(rental.userPhone)} · ${rental.carPlate}\n\nDo you want to ${what}? The car will be locked.`))
      end.mutate(rental.id)
  }

  const update = (next: Record<string, string | null>) => {
    const merged = new URLSearchParams(params)
    for (const [key, value] of Object.entries(next)) {
      if (value === null) merged.delete(key)
      else merged.set(key, value)
    }
    setParams(merged)
  }

  const totalPages = rentals.data ? Math.max(1, Math.ceil(rentals.data.totalCount / PAGE_SIZE)) : 1
  const active = filter === 'Active'

  return (
    <div className="stack">
      <div className="row between">
        <h1>Rentals</h1>
        {rentals.data && <span className="muted small">{rentals.data.totalCount} total</span>}
      </div>

      <div className="segmented" role="tablist" style={{ alignSelf: 'flex-start' }}>
        {FILTERS.map((f) => (
          <button
            key={f.value}
            role="tab"
            aria-selected={filter === f.value}
            className={filter === f.value ? 'active' : ''}
            onClick={() => update({ filter: f.value, page: null })}>
            {f.label}
          </button>
        ))}
      </div>

      {rentals.error && <p className="notice danger">{errorMessage(rentals.error)}</p>}
      {end.error && <p className="notice danger">{errorMessage(end.error)}</p>}

      <div className="card flush">
        <table>
          <thead>
            <tr>
              <th>Customer</th>
              <th>Car</th>
              <th>Status</th>
              <th>Booked</th>
              <th>Time</th>
              <th>Distance</th>
              <th>{active ? 'So far' : 'Price'}</th>
              {active && <th />}
            </tr>
          </thead>
          <tbody>
            {rentals.data?.items.map((r) => (
              <tr key={r.id}>
                <td>
                  <Link to={`/users/${r.userId}`}>{r.userName ?? formatPhone(r.userPhone)}</Link>
                  {r.userName && <div className="muted small">{formatPhone(r.userPhone)}</div>}
                </td>
                <td>
                  <Link to={`/fleet?car=${r.carId}`}>{r.carPlate}</Link>
                  <div className="muted small">{r.carModel}</div>
                </td>
                <td>
                  <span className={`badge rental-${r.status}`}>{RENTAL_STATUS_LABELS[r.status]}</span>
                  {r.cancellationReason && (
                    <div className="muted small">{CANCELLATION_LABELS[r.cancellationReason]}</div>
                  )}
                </td>
                <td className="muted">{formatDateTime(r.reservedAt)}</td>
                <td>{r.inspectionStartedAt ? formatDuration(r.durationSeconds) : '—'}</td>
                <td>{r.distanceKm !== null ? `${r.distanceKm} km` : '—'}</td>
                <td>{formatSom(r.priceTyiyn)}</td>
                {active && (
                  <td>
                    <button
                      className="btn danger"
                      disabled={end.isPending && end.variables === r.id}
                      onClick={() => onEnd(r)}>
                      End
                    </button>
                  </td>
                )}
              </tr>
            ))}
            {rentals.data?.items.length === 0 && (
              <tr>
                <td colSpan={active ? 8 : 7} className="empty">
                  {active ? 'No rentals right now.' : 'No rentals yet.'}
                </td>
              </tr>
            )}
            {rentals.isPending && (
              <tr>
                <td colSpan={8} className="empty">
                  Loading…
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>

      {rentals.data && totalPages > 1 && (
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
