import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'

import { errorMessage } from '../api/client'
import { useLive } from '../api/live'
import { getUsers } from '../api/endpoints'
import { STATUS_LABELS, type VerificationStatus } from '../api/types'
import { StatusBadge } from '../components/StatusBadge'
import { formatDateTime, formatPhone } from '../format'

const PAGE_SIZE = 20
const FILTERS: { value: VerificationStatus | 'All'; label: string }[] = [
  { value: 'Pending', label: 'Waiting for review' },
  { value: 'Rejected', label: STATUS_LABELS.Rejected },
  { value: 'Approved', label: STATUS_LABELS.Approved },
  { value: 'NotSubmitted', label: STATUS_LABELS.NotSubmitted },
  { value: 'All', label: 'All users' },
]

export function UsersPage() {
  // Filter and page live in the URL, so "back" from a user returns to the same list.
  const [params, setParams] = useSearchParams()
  const filter = (params.get('status') ?? 'Pending') as VerificationStatus | 'All'
  const page = Number(params.get('page') ?? '1')
  const search = params.get('q') ?? ''
  const [searchInput, setSearchInput] = useState(search)

  const status = filter === 'All' ? undefined : filter
  const live = useLive()
  const users = useQuery({
    queryKey: ['users', status, search, page],
    queryFn: () => getUsers({ status, search: search || undefined, page, pageSize: PAGE_SIZE }),
    placeholderData: keepPreviousData,
    refetchInterval: filter === 'Pending' && !live ? 30_000 : false,
  })

  const update = (next: Record<string, string | null>) => {
    const merged = new URLSearchParams(params)
    for (const [key, value] of Object.entries(next)) {
      if (value === null) merged.delete(key)
      else merged.set(key, value)
    }
    setParams(merged)
  }

  const totalPages = users.data ? Math.max(1, Math.ceil(users.data.totalCount / PAGE_SIZE)) : 1

  return (
    <div className="stack">
      <div className="row between">
        <h1>Customer verification</h1>
        {users.isFetching && <span className="muted small">Refreshing…</span>}
      </div>

      <div className="row wrap">
        <div className="segmented" role="tablist">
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
        <form
          className="row"
          onSubmit={(e) => {
            e.preventDefault()
            update({ q: searchInput.trim() || null, page: null })
          }}>
          <input
            className="search"
            value={searchInput}
            onChange={(e) => setSearchInput(e.target.value)}
            placeholder="Search by name or phone"
            aria-label="Search users"
          />
          <button className="btn">Search</button>
        </form>
      </div>

      {users.error && <p className="notice danger">{errorMessage(users.error)}</p>}

      <div className="card flush">
        <table>
          <thead>
            <tr>
              <th>Name</th>
              <th>Phone</th>
              <th>Status</th>
              <th>{filter === 'Pending' ? 'Submitted' : 'Registered'}</th>
            </tr>
          </thead>
          <tbody>
            {users.data?.items.map((u) => (
              <tr key={u.id}>
                <td>
                  <Link to={`/users/${u.id}`}>{u.fullName ?? <span className="muted">No name yet</span>}</Link>
                  {u.role === 'Admin' && <span className="tag">operator</span>}
                </td>
                <td>{formatPhone(u.phoneNumber)}</td>
                <td>
                  <StatusBadge status={u.verificationStatus} />
                </td>
                <td className="muted">{formatDateTime(filter === 'Pending' ? u.submittedAt : u.createdAt)}</td>
              </tr>
            ))}
            {users.data?.items.length === 0 && (
              <tr>
                <td colSpan={4} className="empty">
                  {filter === 'Pending' ? 'Nobody is waiting for review. 🎉' : 'No users found.'}
                </td>
              </tr>
            )}
            {users.isPending && (
              <tr>
                <td colSpan={4} className="empty">
                  Loading…
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>

      {users.data && totalPages > 1 && (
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
