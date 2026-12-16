import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useParams } from 'react-router-dom'

import { errorMessage } from '../api/client'
import { getDamageReport, reviewDamage, setServiceMode } from '../api/endpoints'
import { DAMAGE_AREA_LABELS, DAMAGE_STATUS_LABELS, type AdminDamageDetail, type DamageStatus } from '../api/types'
import { DamagePhoto } from '../components/DamagePhoto'
import { FineForm, FinesTable } from '../components/Fines'
import { formatDateTime, formatDuration, formatPhone, formatSom } from '../format'

/**
 * One damage report: the photos, a decision (confirm, dismiss, repaired), and who probably caused it, with the
 * option to fine them.
 */
export function DamageDetailPage() {
  const { id = '' } = useParams()
  const queryClient = useQueryClient()
  const [note, setNote] = useState('')
  const [fining, setFining] = useState(false)

  const detail = useQuery({ queryKey: ['damage', id], queryFn: () => getDamageReport(id) })

  const review = useMutation({
    mutationFn: (status: DamageStatus) => reviewDamage(id, status, note.trim() || null),
    onSuccess: (updated) => {
      queryClient.setQueryData(['damage', id], updated)
      queryClient.invalidateQueries({ queryKey: ['damage', 'list'] })
      setNote('')
    },
  })
  const service = useMutation({
    mutationFn: (carId: string) => setServiceMode(carId, true),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['fleet'] }),
  })

  if (detail.isPending) return <p className="muted">Loading…</p>
  if (detail.error) return <p className="notice danger">{errorMessage(detail.error)}</p>

  const d: AdminDamageDetail = detail.data
  const r = d.report
  const responsible = d.likelyResponsible
  const decisions: { status: DamageStatus; label: string; className: string }[] = (
    [
      { status: 'Confirmed', label: 'Confirm damage', className: 'btn primary' },
      { status: 'Dismissed', label: 'Dismiss', className: 'btn' },
      { status: 'Repaired', label: 'Mark repaired', className: 'btn' },
    ] as const
  ).filter((x) => x.status !== r.status)

  return (
    <div className="stack">
      <Link to="/damage" className="small">
        ← Damage reports
      </Link>

      <div className="row between wrap">
        <div>
          <h1>
            {DAMAGE_AREA_LABELS[r.area]} · {r.carPlate}
          </h1>
          <p className="muted">
            {r.carModel} · reported {formatDateTime(r.createdAt)} {r.foundAtInspection ? 'at the inspection' : 'during the trip'} by{' '}
            <Link to={`/users/${r.reporterId}`}>{r.reporterName ?? formatPhone(r.reporterPhone)}</Link>
            {r.rentalId && (
              <>
                {' · '}
                <Link to={`/rentals/${r.rentalId}`}>rental</Link>
              </>
            )}
          </p>
        </div>
        <span className={`badge damage-${r.status}`}>{DAMAGE_STATUS_LABELS[r.status]}</span>
      </div>

      <div className="card stack">
        <p>{r.description}</p>
        <div className="docs">
          {d.photoIds.map((photoId) => (
            <DamagePhoto key={photoId} reportId={r.id} photoId={photoId} />
          ))}
        </div>
      </div>

      <div className="card stack">
        <h2>Decision</h2>
        {d.reviewedAt && (
          <p className="muted small">
            {DAMAGE_STATUS_LABELS[r.status]} {formatDateTime(d.reviewedAt)}
            {d.reviewNote && `: ${d.reviewNote}`}
          </p>
        )}
        {r.status !== 'Repaired' && (
          <>
            <label className="field">
              <span>Note (optional; the customer sees it on their receipt)</span>
              <textarea value={note} onChange={(e) => setNote(e.target.value)} rows={2} maxLength={500} />
            </label>
            <div className="row wrap">
              {decisions.map((x) => (
                <button key={x.status} className={x.className} disabled={review.isPending} onClick={() => review.mutate(x.status)}>
                  {x.label}
                </button>
              ))}
              <span className="spacer" />
              <button
                className="btn ghost"
                disabled={service.isPending || service.isSuccess}
                onClick={() => window.confirm(`Take ${r.carPlate} off the map for repairs?`) && service.mutate(r.carId)}>
                {service.isSuccess ? 'Car is in service' : 'Send car to service'}
              </button>
            </div>
          </>
        )}
        {(review.error ?? service.error) && <p className="notice danger">{errorMessage(review.error ?? service.error)}</p>}
      </div>

      <h2>Who caused it?</h2>
      {responsible ? (
        <div className="card stack">
          <p className="muted small">
            {r.foundAtInspection
              ? 'Found before driving, so most likely during the previous trip in this car:'
              : 'Reported during this trip:'}
          </p>
          <div className="row between wrap">
            <div>
              <Link to={`/users/${responsible.userId}`}>{responsible.userName ?? formatPhone(responsible.userPhone)}</Link>
              <span className="muted">
                {' · '}
                <Link to={`/rentals/${responsible.id}`}>{formatDateTime(responsible.reservedAt)}</Link>
                {' · '}
                {formatDuration(responsible.durationSeconds)} · {formatSom(responsible.priceTyiyn)}
              </span>
            </div>
            {!fining && (
              <button className="btn danger" onClick={() => setFining(true)}>
                Fine this customer…
              </button>
            )}
          </div>
          {fining && (
            <FineForm
              userId={responsible.userId}
              rentalId={responsible.id}
              damageReportId={r.id}
              defaultType="Damage"
              onDone={() => setFining(false)}
            />
          )}
        </div>
      ) : (
        <p className="muted">No earlier trip in this car.</p>
      )}

      {d.fines.length > 0 && (
        <>
          <h2>Fines for this damage</h2>
          <FinesTable fines={d.fines} />
        </>
      )}

      {d.otherOpenDamage.length > 0 && (
        <>
          <h2>Other open damage on this car</h2>
          <ul className="plain-list">
            {d.otherOpenDamage.map((o) => (
              <li key={o.id}>
                <Link to={`/damage/${o.id}`}>
                  {DAMAGE_AREA_LABELS[o.area]} · {formatDateTime(o.createdAt)}
                </Link>{' '}
                <span className="muted">— {o.description}</span>
              </li>
            ))}
          </ul>
        </>
      )}
    </div>
  )
}
