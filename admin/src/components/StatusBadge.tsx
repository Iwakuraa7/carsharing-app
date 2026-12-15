import { STATUS_LABELS, type VerificationStatus } from '../api/types'

export function StatusBadge({ status }: { status: VerificationStatus }) {
  return <span className={`badge badge-${status}`}>{STATUS_LABELS[status]}</span>
}
