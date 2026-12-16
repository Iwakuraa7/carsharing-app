import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'

import { errorMessage } from '../api/client'
import { useLive } from '../api/live'
import { endRental, getRentals, refundRental, retryRentalCharge } from '../api/endpoints'
import {
  CANCELLATION_LABELS,
  PAYMENT_STATUS_LABELS,
  RENTAL_STATUS_LABELS,
  type AdminRental,
  type RentalFilter,
} from '../api/types'
import { formatDateTime, formatDuration, formatPhone, formatSom } from '../format'

const PAGE_SIZE = 25
const FILTERS: { value: RentalFilter; label: string }[] = [
  { value: 'Active', label: 'Active now' },
  { value: 'Completed', label: 'Completed' },
  { value: 'Cancelled', label: 'Cancelled' },
  { value: 'Unpaid', label: 'Unpaid' },
  { value: 'All', label: 'All' },
]

/**
 * Rentals: what's happening right now, and the history. Operators can end a stuck rental,
 * refund a paid one, and try the card again for an unpaid one.
 */
export function RentalsPage() {
  const [params, setParams] = useSearchParams()
  const filter = (params.get('filter') ?? 'Active') as RentalFilter
  const page = Number(params.get('page') ?? '1')
  const queryClient = useQueryClient()
  const live = useLive()
  const navigate = useNavigate()
  // A click anywhere on a row opens the rental, except on its links and buttons.
  const openRow = (e: React.MouseEvent, id: string) => {
    if (!(e.target as HTMLElement).closest('a, button')) navigate(`/rentals/${id}`)
  }

  const rentals = useQuery({
    queryKey: ['rentals', filter, page],
    queryFn: () => getRentals(filter, page, PAGE_SIZE),
    placeholderData: keepPreviousData,
    refetchInterval: filter === 'Active' && !live ? 5_000 : false, // live updates refresh it otherwise
  })

  const end = useMutation({
    mutationFn: endRental,
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['rentals'] })
      queryClient.invalidateQueries({ queryKey: ['fleet'] })
    },
  })

  const refreshAfterPayment = () => {
    queryClient.invalidateQueries({ queryKey: ['rentals'] })
    queryClient.invalidateQueries({ queryKey: ['payments'] })
  }
  const refund = useMutation({
    mutationFn: (args: { id: string; amountTyiyn: number; reason: string }) =>
      refundRental(args.id, args.amountTyiyn, args.reason),
    onSettled: refreshAfterPayment,
  })
  const retry = useMutation({ mutationFn: retryRentalCharge, onSettled: refreshAfterPayment })

  const onRefund = (rental: AdminRental) => {
    const refundable = rental.payment.paidTyiyn - rental.payment.refundedTyiyn
    const amount = window.prompt(
      `${formatPhone(rental.userPhone)} · ${rental.carPlate}\n\nHow many som to refund? (up to ${formatSom(refundable)})`,
      String(refundable / 100),
    )
    if (amount === null) return
    const amountTyiyn = Math.round(Number(amount.replace(',', '.')) * 100)
    if (!Number.isFinite(amountTyiyn) || amountTyiyn <= 0) return
    const reason = window.prompt('Why is the money returned? (the customer may see this)')
    if (!reason?.trim()) return
    refund.mutate({ id: rental.id, amountTyiyn, reason })
  }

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
      {refund.error && <p className="notice danger">{errorMessage(refund.error)}</p>}
      {retry.error && <p className="notice danger">{errorMessage(retry.error)}</p>}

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
              <th>Payment</th>
              <th />
            </tr>
          </thead>
          <tbody>
            {rentals.data?.items.map((r) => (
              <tr key={r.id} className="clickable" onClick={(e) => openRow(e, r.id)}>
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
                <td>
                  {r.payment.status !== 'None' && (
                    <Link to={`/payments?rental=${r.id}`} title="Show the payments of this rental">
                      <span className={`badge payment-${r.payment.status}`}>{PAYMENT_STATUS_LABELS[r.payment.status]}</span>
                    </Link>
                  )}
                  <div className="muted small">{paymentDetails(r)}</div>
                </td>
                <td>
                  {active ? (
                    <button
                      className="btn danger"
                      disabled={end.isPending && end.variables === r.id}
                      onClick={() => onEnd(r)}>
                      End
                    </button>
                  ) : r.payment.status === 'Unpaid' ? (
                    <button
                      className="btn"
                      disabled={retry.isPending && retry.variables === r.id}
                      onClick={() => retry.mutate(r.id)}>
                      Charge again
                    </button>
                  ) : (
                    r.payment.paidTyiyn > r.payment.refundedTyiyn && (
                      <button
                        className="btn"
                        disabled={refund.isPending && refund.variables?.id === r.id}
                        onClick={() => onRefund(r)}>
                        Refund
                      </button>
                    )
                  )}
                </td>
              </tr>
            ))}
            {rentals.data?.items.length === 0 && (
              <tr>
                <td colSpan={9} className="empty">
                  {active ? 'No rentals right now.' : 'No rentals yet.'}
                </td>
              </tr>
            )}
            {rentals.isPending && (
              <tr>
                <td colSpan={9} className="empty">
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

/** "Visa •• 4242 · refunded 50 som" / "owes 120 som" */
function paymentDetails(r: AdminRental): string {
  const p = r.payment
  const parts: string[] = []
  if (p.cardLabel) parts.push(p.cardLabel)
  if (p.status === 'Held') parts.push(`${formatSom(p.depositTyiyn)} held`)
  if (p.status === 'Unpaid') parts.push(`owes ${formatSom(p.amountDueTyiyn)}`)
  if (p.refundedTyiyn > 0) parts.push(`refunded ${formatSom(p.refundedTyiyn)}`)
  return parts.join(' · ')
}