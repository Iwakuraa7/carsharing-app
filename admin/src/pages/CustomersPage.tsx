import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'

import { errorMessage } from '../api/client'
import { getCustomers } from '../api/endpoints'
import type { CustomerFilter, CustomerSort } from '../api/types'
import { StatusBadge } from '../components/StatusBadge'
import { formatDateTime, formatPhone, formatSom } from '../format'

const PAGE_SIZE = 25
const FILTERS: { value: CustomerFilter; label: string }[] = [
  { value: 'All', label: 'All' },
  { value: 'Verified', label: 'Verified' },
  { value: 'Pending', label: 'Waiting for review' },
  { value: 'WithDebt', label: 'Owe money' },
  { value: 'Blocked', label: 'Blocked' },
]
const SORTS: { value: CustomerSort; label: string }[] = [
  { value: 'Newest', label: 'Newest' },
  { value: 'MostTrips', label: 'Most trips' },
  { value: 'MostSpent', label: 'Spent most' },
  { value: 'LastTrip', label: 'Recently active' },
]

/** Everyone who uses the app: how much they ride and pay, who owes money, who is blocked. */
export function CustomersPage() {
  const [params, setParams] = useSearchParams()
  const filter = (params.get('filter') ?? 'All') as CustomerFilter
  const sort = (params.get('sort') ?? 'Newest') as CustomerSort
  const page = Number(params.get('page') ?? '1')
  const search = params.get('q') ?? ''
  const [typed, setTyped] = useState(search)

  const update = (next: Record<string, string | null>) => {
    const merged = new URLSearchParams(params)
    for (const [key, value] of Object.entries(next)) {
      if (value === null || value === '') merged.delete(key)
      else merged.set(key, value)
    }
    setParams(merged, { replace: true })
  }

  // Search as the operator types, but not on every key press.
  useEffect(() => {
    if (typed.trim() === search) return
    const timer = setTimeout(() => update({ q: typed.trim(), page: null }), 300)
    return () => clearTimeout(timer)
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [typed])

  const customers = useQuery({
    queryKey: ['customers', filter, sort, search, page],
    queryFn: () => getCustomers({ search, filter, sort, page, pageSize: PAGE_SIZE }),
    placeholderData: keepPreviousData,
  })

  const totalPages = customers.data ? Math.max(1, Math.ceil(customers.data.totalCount / PAGE_SIZE)) : 1

  return (
    <div className="stack">
      <div className="row between">
        <h1>Customers</h1>
        {customers.data && <span className="muted small">{customers.data.totalCount} found</span>}
      </div>

      <div className="row wrap between">
        <div className="segmented" role="tablist">
          {FILTERS.map((f) => (
            <button
              key={f.value}
              role="tab"
              aria-selected={filter === f.value}
              className={filter === f.value ? 'active' : ''}
              onClick={() => update({ filter: f.value === 'All' ? null : f.value, page: null })}>
              {f.label}
            </button>
          ))}
        </div>
        <div className="row">
          <label className="row small muted">
            Sort
            <select value={sort} onChange={(e) => update({ sort: e.target.value, page: null })}>
              {SORTS.map((s) => (
                <option key={s.value} value={s.value}>
                  {s.label}
                </option>
              ))}
            </select>
          </label>
          <input
            className="search"
            type="search"
            placeholder="Name or phone"
            value={typed}
            onChange={(e) => setTyped(e.target.value)}
          />
        </div>
      </div>

      {customers.error && <p className="notice danger">{errorMessage(customers.error)}</p>}

      <div className="card flush">
        <table>
          <thead>
            <tr>
              <th>Customer</th>
              <th>Documents</th>
              <th className="num">Trips</th>
              <th className="num">Spent</th>
              <th className="num">Owes</th>
              <th>Last trip</th>
              <th>Joined</th>
            </tr>
          </thead>
          <tbody>
            {customers.data?.items.map((c) => (
              <tr key={c.id}>
                <td>
                  <Link to={`/users/${c.id}`}>{c.fullName ?? formatPhone(c.phoneNumber)}</Link>
                  {c.isBlocked && <span className="badge blocked tag-inline">Blocked</span>}
                  {c.fullName && <div className="muted small">{formatPhone(c.phoneNumber)}</div>}
                </td>
                <td>
                  <StatusBadge status={c.verificationStatus} />
                </td>
                <td className="num">{c.trips}</td>
                <td className="num">{formatSom(c.spentTyiyn)}</td>
                <td className={`num ${c.debtTyiyn > 0 ? 'danger-text' : 'muted'}`}>
                  {c.debtTyiyn > 0 ? formatSom(c.debtTyiyn) : '—'}
                </td>
                <td className="muted">{formatDateTime(c.lastTripAt)}</td>
                <td className="muted">{formatDateTime(c.createdAt)}</td>
              </tr>
            ))}
            {customers.data?.items.length === 0 && (
              <tr>
                <td colSpan={7} className="empty">
                  No customers match.
                </td>
              </tr>
            )}
            {customers.isPending && (
              <tr>
                <td colSpan={7} className="empty">
                  Loading…
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>

      {customers.data && totalPages > 1 && (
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
