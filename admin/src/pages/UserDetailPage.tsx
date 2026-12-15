import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'

import { errorMessage } from '../api/client'
import { approveUser, getUser, rejectUser } from '../api/endpoints'
import { DOCUMENT_LABELS } from '../api/types'
import { DocumentImage } from '../components/DocumentImage'
import { StatusBadge } from '../components/StatusBadge'
import { formatDate, formatDateTime, formatPhone } from '../format'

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
      <Link to="/users" className="small">
        ← Back to list
      </Link>

      <div className="row between wrap">
        <div>
          <h1>{user.fullName ?? 'No name yet'}</h1>
          <p className="muted">{formatPhone(user.phoneNumber)}</p>
        </div>
        <StatusBadge status={user.verificationStatus} />
      </div>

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
