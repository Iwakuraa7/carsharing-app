import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'

import { errorMessage } from '../api/client'
import { approveUser, blockCustomer, getCustomer, getUser, rejectUser, unblockCustomer } from '../api/endpoints'
import { DOCUMENT_LABELS, PAYMENT_STATUS_LABELS, RENTAL_STATUS_LABELS, type CustomerDetails } from '../api/types'
import { DocumentImage } from '../components/DocumentImage'
import { FineForm, FinesTable } from '../components/Fines'
import { StatusBadge } from '../components/StatusBadge'
import { formatDate, formatDateTime, formatDuration, formatPhone, formatSom } from '../format'

const QUICK_REASONS = [
  'A photo is blurry or has glare — please retake it in good light.',
  'The name or date of birth does not match your ID card.',
  'Your driving licence has expired.',
  'Your licence does not include category B.',
  'The selfie must show your face and your ID card together.',
]

export function UserDetailPage() {
  const { id = '' } = useParams()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const [reason, setReason] = useState('')
  const [rejecting, setRejecting] = useState(false)

  const details = useQuery({ queryKey: ['user', id], queryFn: () => getUser(id) })
  const customer = useQuery({
    queryKey: ['customer', id],
    queryFn: () => getCustomer(id),
    enabled: details.data?.user.role === 'Customer',
  })

  const onReviewed = async () => {
    await queryClient.invalidateQueries({ queryKey: ['users'] })
    navigate('/users?status=Pending')
  }
  const approve = useMutation({ mutationFn: () => approveUser(id), onSuccess: onReviewed })
  const reject = useMutation({ mutationFn: () => rejectUser(id, reason.trim()), onSuccess: onReviewed })

  if (details.isPending) return <p className="muted">Loading…</p>
  if (details.error) return <p className="notice danger">{errorMessage(details.error)}</p>

  const { user, age } = details.data
  const isPending = user.verificationStatus === 'Pending'
  const busy = approve.isPending || reject.isPending
  const mutationError = approve.error ?? reject.error

  return (
    <div className="stack">
      <Link to={user.role === 'Customer' && !isPending ? '/customers' : '/users'} className="small">
        ← Back to list
      </Link>

      <div className="row between wrap">
        <div>
          <h1>{user.fullName ?? 'No name yet'}</h1>
          <p className="muted">{formatPhone(user.phoneNumber)}</p>
        </div>
        <div className="row">
          {user.isBlocked && <span className="badge blocked">Blocked</span>}
          <StatusBadge status={user.verificationStatus} />
        </div>
      </div>

      {customer.data && <CustomerActivity customer={customer.data} />}
      {customer.error && <p className="notice danger">{errorMessage(customer.error)}</p>}

      <h2>Profile and documents</h2>

      <div className="card">
        <dl className="facts">
          <div>
            <dt>Date of birth</dt>
            <dd>
              {formatDate(user.dateOfBirth)}
              {user.dateOfBirth && (
                <span className={age < 21 ? 'danger-text' : 'muted'}> · {age} years old</span>
              )}
            </dd>
          </div>
          <div>
            <dt>Registered</dt>
            <dd>{formatDateTime(details.data.createdAt)}</dd>
          </div>
          <div>
            <dt>Submitted</dt>
            <dd>{formatDateTime(details.data.submittedAt)}</dd>
          </div>
          <div>
            <dt>Reviewed</dt>
            <dd>{formatDateTime(details.data.reviewedAt)}</dd>
          </div>
        </dl>
        {user.rejectionReason && (
          <p className="notice danger">
            <strong>Rejection reason:</strong> {user.rejectionReason}
          </p>
        )}
      </div>

      <h2>Documents</h2>
      {user.uploadedDocuments.length === 0 ? (
        <p className="muted">No documents uploaded yet.</p>
      ) : (
        <div className="docs">
          {user.uploadedDocuments.map((type) => (
            <DocumentImage key={type} userId={user.id} type={type} />
          ))}
        </div>
      )}
      {user.missingDocuments.length > 0 && (
        <p className="muted small">Missing: {user.missingDocuments.map((t) => DOCUMENT_LABELS[t]).join(', ')}</p>
      )}

      {isPending && (
        <div className="card stack">
          <h2>Decision</h2>
          <p className="muted small">
            Check that the name and photo match on every document, the licence is valid and has category B, and the
            person is at least 21.
          </p>

          {!rejecting ? (
            <div className="row">
              <button className="btn primary" disabled={busy} onClick={() => approve.mutate()}>
                {approve.isPending ? 'Approving…' : 'Approve'}
              </button>
              <button className="btn danger" disabled={busy} onClick={() => setRejecting(true)}>
                Reject…
              </button>
            </div>
          ) : (
            <div className="stack">
              <label className="field">
                <span>Reason (the customer will see this)</span>
                <textarea
                  value={reason}
                  onChange={(e) => setReason(e.target.value)}
                  rows={3}
                  maxLength={500}
                  autoFocus
                />
              </label>
              <div className="row wrap">
                {QUICK_REASONS.map((r) => (
                  <button key={r} type="button" className="chip" onClick={() => setReason(r)}>
                    {r}
                  </button>
                ))}
              </div>
              <div className="row">
                <button
                  className="btn danger"
                  disabled={busy || !reason.trim()}
                  onClick={() => reject.mutate()}>
                  {reject.isPending ? 'Rejecting…' : 'Reject'}
                </button>
                <button className="btn ghost" disabled={busy} onClick={() => setRejecting(false)}>
                  Cancel
                </button>
              </div>
            </div>
          )}

          {mutationError && <p className="notice danger">{errorMessage(mutationError)}</p>}
        </div>
      )}
    </div>
  )
}

const BLOCK_REASONS = [
  'Left the car outside the service zone.',
  'Damaged a car and did not report it.',
  'Unpaid fines.',
  'Suspected fraud: someone else drives on this account.',
]

/** Trips, money, cards and blocking for one customer. */
function CustomerActivity({ customer }: { customer: CustomerDetails }) {
  const queryClient = useQueryClient()
  const [blocking, setBlocking] = useState(false)
  const [fining, setFining] = useState(false)
  const [reason, setReason] = useState('')

  const onDone = (updated: CustomerDetails) => {
    queryClient.setQueryData(['customer', customer.id], updated)
    queryClient.invalidateQueries({ queryKey: ['user', customer.id] })
    queryClient.invalidateQueries({ queryKey: ['customers'] })
    setBlocking(false)
    setReason('')
  }
  const block = useMutation({ mutationFn: () => blockCustomer(customer.id, reason.trim()), onSuccess: onDone })
  const unblock = useMutation({ mutationFn: () => unblockCustomer(customer.id), onSuccess: onDone })
  const s = customer.stats
  const error = block.error ?? unblock.error

  return (
    <>
      {customer.isBlocked ? (
        <div className="notice danger row between wrap">
          <span>
            <strong>Blocked</strong> {formatDateTime(customer.blockedAt)}: {customer.blockReason} The customer can't book
            cars.
          </span>
          <button className="btn" disabled={unblock.isPending} onClick={() => unblock.mutate()}>
            {unblock.isPending ? 'Unblocking…' : 'Unblock'}
          </button>
        </div>
      ) : blocking ? (
        <div className="card stack">
          <h2>Block this customer</h2>
          <p className="muted small">
            They won't be able to book a car until unblocked. A trip in progress can still be finished.
          </p>
          <label className="field">
            <span>Reason (the customer will see this)</span>
            <textarea value={reason} onChange={(e) => setReason(e.target.value)} rows={2} maxLength={500} autoFocus />
          </label>
          <div className="row wrap">
            {BLOCK_REASONS.map((r) => (
              <button key={r} type="button" className="chip" onClick={() => setReason(r)}>
                {r}
              </button>
            ))}
          </div>
          <div className="row">
            <button className="btn danger" disabled={block.isPending || !reason.trim()} onClick={() => block.mutate()}>
              {block.isPending ? 'Blocking…' : 'Block'}
            </button>
            <button className="btn ghost" onClick={() => setBlocking(false)}>
              Cancel
            </button>
          </div>
        </div>
      ) : null}
      {error && <p className="notice danger">{errorMessage(error)}</p>}

      <div className="tiles">
        <div className="tile">
          <span className="tile-label">Trips</span>
          <span className="tile-value">{s.trips}</span>
          <span className="muted small">{s.cancelledBookings} bookings cancelled</span>
        </div>
        <div className="tile">
          <span className="tile-label">Spent</span>
          <span className="tile-value">{formatSom(s.spentTyiyn)}</span>
          <span className="muted small">{s.refundedTyiyn > 0 ? `after ${formatSom(s.refundedTyiyn)} refunded` : 'no refunds'}</span>
        </div>
        <div className="tile">
          <span className="tile-label">Owes</span>
          <span className={`tile-value ${s.debtTyiyn > 0 ? 'danger-text' : ''}`}>{formatSom(s.debtTyiyn)}</span>
          <span className="muted small">{s.debtTyiyn > 0 ? 'cannot book until paid' : 'nothing'}</span>
        </div>
        <div className="tile">
          <span className="tile-label">Driven</span>
          <span className="tile-value">{s.distanceKm.toLocaleString('ru-RU')} km</span>
          <span className="muted small">{formatDuration(s.drivingSeconds)} behind the wheel</span>
        </div>
        <div className="tile">
          <span className="tile-label">Last trip</span>
          <span className="tile-value small-value">{formatDateTime(s.lastTripAt)}</span>
          <span className="muted small">first {formatDateTime(s.firstTripAt)}</span>
        </div>
      </div>

      <div className="row between">
        <h2>Trips</h2>
        {!customer.isBlocked && !blocking && (
          <button className="btn ghost danger-text" onClick={() => setBlocking(true)}>
            Block customer…
          </button>
        )}
      </div>
      <div className="card flush">
        <table>
          <thead>
            <tr>
              <th>Booked</th>
              <th>Car</th>
              <th>Status</th>
              <th>Time</th>
              <th className="num">Price</th>
              <th>Payment</th>
            </tr>
          </thead>
          <tbody>
            {customer.rentals.map((r) => (
              <tr key={r.id}>
                <td>
                  <Link to={`/rentals/${r.id}`}>{formatDateTime(r.reservedAt)}</Link>
                </td>
                <td>
                  {r.carPlate} <span className="muted small">{r.carModel}</span>
                </td>
                <td>
                  <span className={`badge rental-${r.status}`}>{RENTAL_STATUS_LABELS[r.status]}</span>
                </td>
                <td>{r.inspectionStartedAt ? formatDuration(r.durationSeconds) : '—'}</td>
                <td className="num">{formatSom(r.priceTyiyn)}</td>
                <td>
                  {r.payment.status !== 'None' && (
                    <span className={`badge payment-${r.payment.status}`}>{PAYMENT_STATUS_LABELS[r.payment.status]}</span>
                  )}
                </td>
              </tr>
            ))}
            {customer.rentals.length === 0 && (
              <tr>
                <td colSpan={6} className="empty">
                  No trips yet.
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>
      {customer.rentals.length >= 50 && <p className="muted small">Showing the latest 50.</p>}

      <div className="row between">
        <h2>Fines</h2>
        {!fining && (
          <button className="btn ghost" onClick={() => setFining(true)}>
            Issue fine…
          </button>
        )}
      </div>
      {fining && <FineForm userId={customer.id} onDone={() => setFining(false)} />}
      {(customer.fines.length > 0 || fining) && <FinesTable fines={customer.fines} showCustomer={false} />}
      {customer.fines.length === 0 && !fining && <p className="muted">No fines.</p>}

      <h2>Cards</h2>
      {customer.cards.length === 0 ? (
        <p className="muted">No cards added.</p>
      ) : (
        <div className="row wrap">
          {customer.cards.map((c) => (
            <span key={c.id} className={`chip static ${c.removedAt ? 'removed' : ''}`}>
              {c.label} · {String(c.expMonth).padStart(2, '0')}/{String(c.expYear).slice(-2)}
              {c.isDefault && !c.removedAt && ' · default'}
              {c.removedAt && ` · removed ${formatDate(c.removedAt.slice(0, 10))}`}
            </span>
          ))}
        </div>
      )}
      <p className="muted small">
        {customer.phones === 0 ? 'No phone gets notifications.' : `Notifications go to ${customer.phones} phone(s).`}
      </p>
    </>
  )
}
