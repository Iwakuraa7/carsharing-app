import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useParams } from 'react-router-dom'

import { errorMessage } from '../api/client'
import { endRental, getFines, getRental, refundRental, retryRentalCharge } from '../api/endpoints'
import {
  CANCELLATION_LABELS,
  PAYMENT_KIND_LABELS,
  PAYMENT_STATUS_LABELS,
  RENTAL_EVENT_LABELS,
  RENTAL_STATUS_LABELS,
  type AdminRentalDetail,
  type RentalActor,
} from '../api/types'
import { FineForm, FinesTable } from '../components/Fines'
import { formatDateTime, formatDuration, formatPhone, formatSom } from '../format'

const ACTOR_LABELS: Record<RentalActor, string> = {
  Customer: 'customer',
  Operator: 'operator',
  System: 'automatically',
}

const ACTIVE = new Set(['Reserved', 'Inspection', 'Driving', 'Parked'])

/** One rental in full: what happened when, how the price adds up, and every payment. */
export function RentalDetailPage() {
  const { id = '' } = useParams()
  const queryClient = useQueryClient()
  const detail = useQuery({ queryKey: ['rental', id], queryFn: () => getRental(id) })

  const refresh = () => {
    queryClient.invalidateQueries({ queryKey: ['rental', id] })
    queryClient.invalidateQueries({ queryKey: ['rentals'] })
    queryClient.invalidateQueries({ queryKey: ['payments'] })
  }
  const end = useMutation({ mutationFn: () => endRental(id), onSettled: refresh })
  const retry = useMutation({ mutationFn: () => retryRentalCharge(id), onSettled: refresh })
  const refund = useMutation({
    mutationFn: (args: { amountTyiyn: number; reason: string }) => refundRental(id, args.amountTyiyn, args.reason),
    onSettled: refresh,
  })

  if (detail.isPending) return <p className="muted">Loading…</p>
  if (detail.error) return <p className="notice danger">{errorMessage(detail.error)}</p>

  const d = detail.data
  const r = d.rental
  const p = r.payment
  const active = ACTIVE.has(r.status)
  const refundable = p.paidTyiyn - p.refundedTyiyn
  const mutationError = end.error ?? retry.error ?? refund.error

  const onRefund = () => {
    const amount = window.prompt(`How many som to refund? (up to ${formatSom(refundable)})`, String(refundable / 100))
    if (amount === null) return
    const amountTyiyn = Math.round(Number(amount.replace(',', '.')) * 100)
    if (!Number.isFinite(amountTyiyn) || amountTyiyn <= 0) return
    const reason = window.prompt('Why is the money returned? (the customer may see this)')
    if (reason?.trim()) refund.mutate({ amountTyiyn, reason })
  }

  const onEnd = () => {
    const what = r.status === 'Reserved' || r.status === 'Inspection' ? 'cancel this booking' : 'end this trip'
    if (window.confirm(`Do you want to ${what}? The car will be locked.`)) end.mutate()
  }

  return (
    <div className="stack">
      <Link to="/rentals" className="small">
        ← Rentals
      </Link>

      <div className="row between wrap">
        <div>
          <h1>
            {r.carPlate} · {r.carModel}
          </h1>
          <p className="muted">
            <Link to={`/users/${r.userId}`}>{r.userName ?? formatPhone(r.userPhone)}</Link>
            {r.userName && ` · ${formatPhone(r.userPhone)}`} · booked {formatDateTime(r.reservedAt)}
          </p>
        </div>
        <div className="row">
          <span className={`badge rental-${r.status}`}>{RENTAL_STATUS_LABELS[r.status]}</span>
          {p.status !== 'None' && (
            <span className={`badge payment-${p.status}`}>{PAYMENT_STATUS_LABELS[p.status]}</span>
          )}
        </div>
      </div>

      <div className="row wrap">
        {active && (
          <button className="btn danger" disabled={end.isPending} onClick={onEnd}>
            {r.status === 'Reserved' || r.status === 'Inspection' ? 'Cancel booking' : 'End trip'}
          </button>
        )}
        {p.status === 'Unpaid' && (
          <button className="btn" disabled={retry.isPending} onClick={() => retry.mutate()}>
            Charge again ({formatSom(p.amountDueTyiyn)})
          </button>
        )}
        {!active && refundable > 0 && (
          <button className="btn" disabled={refund.isPending} onClick={onRefund}>
            Refund…
          </button>
        )}
        <Link className="btn ghost" to={`/fleet?car=${r.carId}`}>
          Show car on map
        </Link>
      </div>
      {mutationError && <p className="notice danger">{errorMessage(mutationError)}</p>}

      <div className="card">
        <dl className="facts">
          <Fact label="Price">{formatSom(r.priceTyiyn)}</Fact>
          <Fact label="Paid">
            {formatSom(p.paidTyiyn)}
            {p.refundedTyiyn > 0 && <span className="muted"> · refunded {formatSom(p.refundedTyiyn)}</span>}
          </Fact>
          {p.amountDueTyiyn > 0 && (
            <Fact label="Owed">
              <span className="danger-text">{formatSom(p.amountDueTyiyn)}</span>
            </Fact>
          )}
          <Fact label="Card">{p.cardLabel ?? '—'}</Fact>
          <Fact label="Distance">
            {r.distanceKm !== null ? `${r.distanceKm} km` : '—'}
            {d.startOdometerKm !== null && (
              <div className="muted small">
                {d.startOdometerKm.toLocaleString('ru-RU')} → {d.endOdometerKm?.toLocaleString('ru-RU') ?? '…'} km
              </div>
            )}
          </Fact>
          <Fact label="Class">{d.carClass}</Fact>
          {r.cancellationReason && <Fact label="Cancelled">{CANCELLATION_LABELS[r.cancellationReason]}</Fact>}
          {r.status === 'Reserved' && <Fact label="Booking runs out">{formatDateTime(d.reservationExpiresAt)}</Fact>}
        </dl>
      </div>

      <h2>How the price adds up</h2>
      <div className="card flush">
        <table>
          <tbody>
            <PriceRow
              label={`Inspection (first ${d.freeInspectionMinutes} min free)`}
              seconds={d.inspectionSeconds}
              billable={Math.max(0, d.inspectionSeconds - d.freeInspectionMinutes * 60)}
              rate={d.parkingRateTyiynPerMinute}
            />
            <PriceRow label="Driving" seconds={d.drivingSeconds} rate={d.drivingRateTyiynPerMinute} />
            <PriceRow label="Parked" seconds={d.parkingSeconds} rate={d.parkingRateTyiynPerMinute} />
            <tr>
              <td>
                <strong>Total</strong>
              </td>
              <td />
              <td className="num">
                <strong>{formatSom(r.priceTyiyn)}</strong>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
      <p className="muted small">
        Rates are per minute, billed by the second. Inspection past the free minutes costs the parking rate.
      </p>

      <h2>Timeline</h2>
      <ol className="timeline card">
        {d.events.map((e, i) => (
          <li key={i}>
            <span className="when">{formatDateTime(e.at)}</span>
            <span className="what">
              {RENTAL_EVENT_LABELS[e.type]}
              <span className="muted"> · {ACTOR_LABELS[e.actor]}</span>
              {i > 0 && <span className="muted small"> · +{formatDuration(secondsBetween(d.events[i - 1].at, e.at))}</span>}
            </span>
            <span className="where muted small">
              {e.odometerKm !== null && `${e.odometerKm.toLocaleString('ru-RU')} km`}
              {e.latitude !== null && e.longitude !== null && (
                <>
                  {' · '}
                  <a
                    href={`https://www.openstreetmap.org/?mlat=${e.latitude}&mlon=${e.longitude}#map=17/${e.latitude}/${e.longitude}`}
                    target="_blank"
                    rel="noreferrer">
                    {e.latitude.toFixed(5)}, {e.longitude.toFixed(5)}
                  </a>
                </>
              )}
            </span>
          </li>
        ))}
        {active && (
          <li className="muted">
            <span className="when">now</span>
            <span className="what">{RENTAL_STATUS_LABELS[r.status]}…</span>
          </li>
        )}
      </ol>

      <h2>Payments</h2>
      <Payments detail={d} />

      {!active && <RentalFines rentalId={r.id} userId={r.userId} />}
    </div>
  )
}

/** Fines for this trip (a camera ticket, a dirty car…), and issuing a new one. */
function RentalFines({ rentalId, userId }: { rentalId: string; userId: string }) {
  const [fining, setFining] = useState(false)
  const fines = useQuery({
    queryKey: ['fines', 'user', userId],
    queryFn: () => getFines({ userId, page: 1, pageSize: 100 }),
  })
  const forTrip = fines.data?.items.filter((f) => f.rentalId === rentalId) ?? []

  return (
    <>
      <div className="row between">
        <h2>Fines</h2>
        {!fining && (
          <button className="btn ghost" onClick={() => setFining(true)}>
            Issue fine for this trip…
          </button>
        )}
      </div>
      {fining && <FineForm userId={userId} rentalId={rentalId} onDone={() => setFining(false)} />}
      {forTrip.length > 0 ? <FinesTable fines={forTrip} showCustomer={false} /> : !fining && <p className="muted">No fines for this trip.</p>}
    </>
  )
}

function Fact({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div>
      <dt>{label}</dt>
      <dd>{children}</dd>
    </div>
  )
}

/** One line of the price: time × rate. The total row is the backend's figure, so rounding stays exact. */
function PriceRow({ label, seconds, billable = seconds, rate }: { label: string; seconds: number; billable?: number; rate: number }) {
  return (
    <tr>
      <td>{label}</td>
      <td className="muted">
        {formatDuration(seconds)}
        {billable > 0 && ` · ${formatSom(rate)}/min`}
      </td>
      <td className="num muted">{formatSom(Math.round((billable * rate) / 60))}</td>
    </tr>
  )
}

function Payments({ detail }: { detail: AdminRentalDetail }) {
  if (detail.payments.length === 0) return <p className="muted">No payments for this rental.</p>
  return (
    <div className="card flush">
      <table>
        <thead>
          <tr>
            <th>When</th>
            <th>What</th>
            <th className="num">Amount</th>
            <th>Result</th>
          </tr>
        </thead>
        <tbody>
          {detail.payments.map((p) => (
            <tr key={p.id}>
              <td className="muted">{formatDateTime(p.createdAt)}</td>
              <td>
                {PAYMENT_KIND_LABELS[p.kind]}
                {p.cardLabel && <div className="muted small">{p.cardLabel}</div>}
                {p.note && <div className="muted small">“{p.note}”</div>}
              </td>
              <td className={`num ${p.kind === 'Refund' ? 'refund' : ''}`}>
                {p.kind === 'Refund' ? '−' : ''}
                {formatSom(p.amountTyiyn)}
              </td>
              <td>{p.succeeded ? <span className="muted">OK</span> : <span className="danger-text">{p.error ?? 'Failed'}</span>}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

const secondsBetween = (a: string, b: string) => (new Date(b).getTime() - new Date(a).getTime()) / 1000
