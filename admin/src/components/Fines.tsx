import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link } from 'react-router-dom'

import { errorMessage } from '../api/client'
import { cancelFine, chargeFine, issueFine } from '../api/endpoints'
import { FINE_STATUS_LABELS, FINE_TYPE_LABELS, FINE_TYPES, type AdminFine, type FineType } from '../api/types'
import { formatDateTime, formatPhone, formatSom } from '../format'

const QUICK_REASONS: Record<FineType, string[]> = {
  TrafficTicket: ['Speed camera ticket during your trip.', 'Red light camera ticket during your trip.'],
  Parking: ['The car was towed from a no-parking spot.', 'Parking ticket for the place you left the car.'],
  Cleaning: ['The car was left dirty and needed cleaning.', 'Smoking in the car.'],
  Damage: ['Damage to the car during your trip that was not reported.'],
  LostItem: ['The car documents were lost.', 'The charging cable was not returned.'],
  Other: [],
}

/** Everything that may show fines: refresh it all after a change. */
function useRefreshFines() {
  const queryClient = useQueryClient()
  return () => {
    for (const key of ['fines', 'customer', 'customers', 'damage', 'rental', 'report', 'payments'])
      queryClient.invalidateQueries({ queryKey: [key] })
  }
}

/**
 * Issues a fine. It is charged to the customer's main card at once; if that fails, the customer owes it and can't
 * book until they pay.
 */
export function FineForm(props: {
  userId: string
  rentalId?: string | null
  damageReportId?: string | null
  defaultType?: FineType
  onDone(): void
}) {
  const refresh = useRefreshFines()
  const [type, setType] = useState<FineType>(props.defaultType ?? 'TrafficTicket')
  const [amount, setAmount] = useState('')
  const [description, setDescription] = useState('')

  const amountTyiyn = Math.round(Number(amount.replace(',', '.').replace(/\s/g, '')) * 100)
  const valid = Number.isFinite(amountTyiyn) && amountTyiyn >= 100 && description.trim().length > 0

  const issue = useMutation({
    mutationFn: () =>
      issueFine({
        userId: props.userId,
        type,
        amountTyiyn,
        description: description.trim(),
        rentalId: props.rentalId ?? null,
        damageReportId: props.damageReportId ?? null,
      }),
    onSuccess: () => {
      refresh()
      props.onDone()
    },
  })

  return (
    <div className="card stack">
      <h2>Issue a fine</h2>
      <p className="muted small">
        It is charged to the customer's main card right away. If the bank refuses, the customer owes it and can't book
        until it is paid. They get a notification either way.
      </p>
      <div className="row wrap">
        <label className="field">
          <span>Type</span>
          <select value={type} onChange={(e) => setType(e.target.value as FineType)}>
            {FINE_TYPES.map((t) => (
              <option key={t.value} value={t.value}>
                {t.label}
              </option>
            ))}
          </select>
        </label>
        <label className="field">
          <span>Amount, som</span>
          <input inputMode="decimal" value={amount} onChange={(e) => setAmount(e.target.value)} placeholder="500" style={{ width: 120 }} />
        </label>
      </div>
      <label className="field">
        <span>What for (the customer will see this)</span>
        <textarea value={description} onChange={(e) => setDescription(e.target.value)} rows={2} maxLength={500} />
      </label>
      {QUICK_REASONS[type].length > 0 && (
        <div className="row wrap">
          {QUICK_REASONS[type].map((r) => (
            <button key={r} type="button" className="chip" onClick={() => setDescription(r)}>
              {r}
            </button>
          ))}
        </div>
      )}
      {issue.error && <p className="notice danger">{errorMessage(issue.error)}</p>}
      <div className="row">
        <button className="btn danger" disabled={!valid || issue.isPending} onClick={() => issue.mutate()}>
          {issue.isPending ? 'Issuing…' : valid ? `Fine ${formatSom(amountTyiyn)}` : 'Fine'}
        </button>
        <button className="btn ghost" disabled={issue.isPending} onClick={props.onDone}>
          Cancel
        </button>
      </div>
    </div>
  )
}

/** Fines with their state, and the actions on them: charge an unpaid one again, cancel (refunds a paid one). */
export function FinesTable({ fines, showCustomer = true, empty = 'No fines.' }: { fines: AdminFine[]; showCustomer?: boolean; empty?: string }) {
  const refresh = useRefreshFines()
  const charge = useMutation({ mutationFn: chargeFine, onSettled: refresh })
  const cancel = useMutation({
    mutationFn: (args: { id: string; reason: string }) => cancelFine(args.id, args.reason),
    onSettled: refresh,
  })

  const onCancel = (fine: AdminFine) => {
    const what = fine.status === 'Paid' ? `${formatSom(fine.amountTyiyn)} will be refunded to the card. ` : ''
    const reason = window.prompt(`${what}Why is the fine cancelled? (the customer may see this)`)
    if (reason?.trim()) cancel.mutate({ id: fine.id, reason: reason.trim() })
  }

  const error = charge.error ?? cancel.error
  return (
    <>
      {error && <p className="notice danger">{errorMessage(error)}</p>}
      <div className="card flush">
        <table>
          <thead>
            <tr>
              <th>Issued</th>
              {showCustomer && <th>Customer</th>}
              <th>Fine</th>
              <th>Trip</th>
              <th className="num">Amount</th>
              <th>Status</th>
              <th />
            </tr>
          </thead>
          <tbody>
            {fines.map((f) => (
              <tr key={f.id}>
                <td className="muted">{formatDateTime(f.issuedAt)}</td>
                {showCustomer && (
                  <td>
                    <Link to={`/users/${f.userId}`}>{f.userName ?? formatPhone(f.userPhone)}</Link>
                  </td>
                )}
                <td className="wrap-cell">
                  {FINE_TYPE_LABELS[f.type]}
                  <div className="muted small">{f.description}</div>
                  {f.damageReportId && (
                    <Link className="small" to={`/damage/${f.damageReportId}`}>
                      Damage report
                    </Link>
                  )}
                </td>
                <td>
                  {f.rentalId ? (
                    <Link to={`/rentals/${f.rentalId}`}>{f.carPlate}</Link>
                  ) : (
                    <span className="muted">—</span>
                  )}
                  {f.carModel && <div className="muted small">{f.carModel}</div>}
                </td>
                <td className={`num ${f.status === 'Cancelled' ? 'muted strike' : ''}`}>{formatSom(f.amountTyiyn)}</td>
                <td>
                  <span className={`badge fine-${f.status}`}>{FINE_STATUS_LABELS[f.status]}</span>
                  {f.status === 'Cancelled' && f.cancelReason && <div className="muted small wrap-cell">{f.cancelReason}</div>}
                  {f.paidAt && f.status === 'Paid' && <div className="muted small">{formatDateTime(f.paidAt)}</div>}
                </td>
                <td>
                  <div className="row">
                    {f.status === 'Unpaid' && (
                      <button className="btn" disabled={charge.isPending && charge.variables === f.id} onClick={() => charge.mutate(f.id)}>
                        Charge again
                      </button>
                    )}
                    {f.status !== 'Cancelled' && (
                      <button
                        className="btn ghost"
                        disabled={cancel.isPending && cancel.variables?.id === f.id}
                        onClick={() => onCancel(f)}>
                        Cancel
                      </button>
                    )}
                  </div>
                </td>
              </tr>
            ))}
            {fines.length === 0 && (
              <tr>
                <td colSpan={showCustomer ? 7 : 6} className="empty">
                  {empty}
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>
    </>
  )
}
