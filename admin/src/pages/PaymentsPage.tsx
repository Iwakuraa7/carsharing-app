import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router-dom'

import { errorMessage } from '../api/client'
import { useLive } from '../api/live'
import { getPayments } from '../api/endpoints'
import { PAYMENT_KIND_LABELS } from '../api/types'
import { formatDateTime, formatPhone, formatSom } from '../format'

const PAGE_SIZE = 50

/** Every call to the bank (deposit holds, charges, refunds) and its answer, newest first. */
export function PaymentsPage() {
  const [params, setParams] = useSearchParams()
  const rentalId = params.get('rental') ?? undefined
  const failedOnly = params.get('failed') === '1'
  const page = Number(params.get('page') ?? '1')
  const live = useLive()

  const payments = useQuery({
    queryKey: ['payments', rentalId, failedOnly, page],
    queryFn: () => getPayments({ rentalId, failedOnly, page, pageSize: PAGE_SIZE }),
    placeholderData: keepPreviousData,
    refetchInterval: live ? false : 10_000, // live updates refresh it when a rental's money changes
  })

  const update = (next: Record<string, string | null>) => {
    const merged = new URLSearchParams(params)
    for (const [key, value] of Object.entries(next)) {
      if (value === null) merged.delete(key)
      else merged.set(key, value)
    }
    setParams(merged)
  }

  const totalPages = payments.data ? Math.max(1, Math.ceil(payments.data.totalCount / PAGE_SIZE)) : 1

  return (
    <div className="stack">
      <div className="row between">
        <h1>Payments</h1>
        {payments.data && <span className="muted small">{payments.data.totalCount} total</span>}
      </div>

      <div className="row">
        <div className="segmented" role="tablist">
          <button role="tab" aria-selected={!failedOnly} className={!failedOnly ? 'active' : ''} onClick={() => update({ failed: null, page: null })}>
            All
          </button>
          <button role="tab" aria-selected={failedOnly} className={failedOnly ? 'active' : ''} onClick={() => update({ failed: '1', page: null })}>
            Refused by the bank
          </button>
        </div>
        {rentalId && (
          <span className="chip">
            One rental{' '}
            <button className="link" onClick={() => update({ rental: null, page: null })} aria-label="Show all rentals">
              ×
            </button>
          </span>
        )}
      </div>

      <p className="muted small">
        The fake payment provider is used: no real money moves. Deposits are held when booking and released after the
        trip; the price is taken from the deposit, anything above it is charged to the card.
      </p>

      {payments.error && <p className="notice danger">{errorMessage(payments.error)}</p>}

      <div className="card flush">
        <table>
          <thead>
            <tr>
              <th>When</th>
              <th>Customer</th>
              <th>What</th>
              <th>Amount</th>
              <th>Card</th>
              <th>Result</th>
              <th>Rental</th>
            </tr>
          </thead>
          <tbody>
            {payments.data?.items.map((p) => (
              <tr key={p.id}>
                <td className="muted">{formatDateTime(p.createdAt)}</td>
                <td>
                  <Link to={`/users/${p.userId}`}>{p.userName ?? formatPhone(p.userPhone)}</Link>
                  {p.userName && <div className="muted small">{formatPhone(p.userPhone)}</div>}
                </td>
                <td>
                  {PAYMENT_KIND_LABELS[p.kind]}
                  {p.note && <div className="muted small">{p.note}</div>}
                </td>
                <td className={p.kind === 'Refund' ? 'refund' : undefined}>
                  {p.kind === 'Refund' ? '−' : ''}
                  {formatSom(p.amountTyiyn)}
                </td>
                <td className="muted">{p.cardLabel ?? '—'}</td>
                <td>
                  {p.succeeded ? (
                    <span className="badge payment-Paid">OK</span>
                  ) : (
                    <>
                      <span className="badge payment-Unpaid">Refused</span>
                      {p.error && <div className="muted small">{p.error}</div>}
                    </>
                  )}
                </td>
                <td>
                  {p.rentalId ? (
                    <button className="link" onClick={() => update({ rental: p.rentalId, page: null })}>
                      {p.rentalId.slice(0, 8)}
                    </button>
                  ) : (
                    <span className="muted small">no booking</span>
                  )}
                </td>
              </tr>
            ))}
            {payments.data?.items.length === 0 && (
              <tr>
                <td colSpan={7} className="empty">
                  No payments yet.
                </td>
              </tr>
            )}
            {payments.isPending && (
              <tr>
                <td colSpan={7} className="empty">
                  Loading…
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>

      {payments.data && totalPages > 1 && (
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
