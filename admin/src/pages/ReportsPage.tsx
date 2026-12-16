import { keepPreviousData, useMutation, useQuery } from '@tanstack/react-query'
import { useSearchParams } from 'react-router-dom'

import { errorMessage } from '../api/client'
import { downloadRentalsCsv, getReport } from '../api/endpoints'
import type { ReportTotals } from '../api/types'
import { ColumnChart } from '../components/ColumnChart'
import { formatDuration, formatSom } from '../format'

/** Today in Bishkek (UTC+6 all year), as "YYYY-MM-DD". */
function bishkekToday() {
  return new Date(Date.now() + 6 * 3_600_000).toISOString().slice(0, 10)
}

function addDays(day: string, days: number) {
  const date = new Date(`${day}T00:00:00Z`)
  date.setUTCDate(date.getUTCDate() + days)
  return date.toISOString().slice(0, 10)
}

const PRESETS = [
  { key: '7d', label: '7 days', range: (today: string) => [addDays(today, -6), today] },
  { key: '30d', label: '30 days', range: (today: string) => [addDays(today, -29), today] },
  { key: 'month', label: 'This month', range: (today: string) => [`${today.slice(0, 8)}01`, today] },
  {
    key: 'last-month',
    label: 'Last month',
    range: (today: string) => {
      const lastDay = addDays(`${today.slice(0, 8)}01`, -1)
      return [`${lastDay.slice(0, 8)}01`, lastDay]
    },
  },
] as const

const dayLabel = new Intl.DateTimeFormat('ru-RU', { day: '2-digit', month: '2-digit', timeZone: 'UTC' })
const dayTitle = new Intl.DateTimeFormat('en-GB', { weekday: 'short', day: 'numeric', month: 'short', timeZone: 'UTC' })
const asDate = (day: string) => new Date(`${day}T00:00:00Z`)
const som = (value: number) => `${value.toLocaleString('ru-RU')} som`

/** Business numbers for any period of days: trips, money, customers and how busy the cars are. */
export function ReportsPage() {
  const [params, setParams] = useSearchParams()
  const today = bishkekToday()
  const [defaultFrom, defaultTo] = PRESETS[1].range(today)
  const from = params.get('from') ?? defaultFrom
  const to = params.get('to') ?? defaultTo
  const preset = PRESETS.find((p) => {
    const [f, t] = p.range(today)
    return f === from && t === to
  })?.key

  const report = useQuery({
    queryKey: ['report', from, to],
    queryFn: () => getReport(from, to),
    placeholderData: keepPreviousData,
    enabled: from <= to,
  })
  const csv = useMutation({ mutationFn: () => downloadRentalsCsv(from, to) })

  const setRange = (f: string, t: string) => setParams({ from: f, to: t }, { replace: true })
  const data = report.data
  const days = data?.days.length ?? 0

  return (
    <div className="stack">
      <div className="row between wrap">
        <h1>Reports</h1>
        <button className="btn" disabled={csv.isPending || from > to} onClick={() => csv.mutate()}>
          {csv.isPending ? 'Preparing…' : 'Download rentals (CSV)'}
        </button>
      </div>

      <div className="row wrap">
        <div className="segmented" role="tablist">
          {PRESETS.map((p) => (
            <button
              key={p.key}
              role="tab"
              aria-selected={preset === p.key}
              className={preset === p.key ? 'active' : ''}
              onClick={() => setRange(...(p.range(today) as [string, string]))}>
              {p.label}
            </button>
          ))}
        </div>
        <input type="date" value={from} max={to} onChange={(e) => e.target.value && setRange(e.target.value, to)} aria-label="From" />
        <span className="muted">–</span>
        <input type="date" value={to} min={from} max={today} onChange={(e) => e.target.value && setRange(from, e.target.value)} aria-label="To" />
        <span className="muted small">Bishkek time · a rental counts on the day it ended</span>
      </div>

      {report.error && <p className="notice danger">{errorMessage(report.error)}</p>}
      {csv.error && <p className="notice danger">{errorMessage(csv.error)}</p>}
      {report.isPending && <p className="muted">Loading…</p>}

      {data && (
        <>
          <div className="tiles">
            <Tile label="Revenue" value={formatSom(roundSom(data.totals.revenueTyiyn))} metric="revenueTyiyn" totals={data.totals} previous={data.previous}
              note={data.totals.refundsTyiyn > 0 ? `after ${formatSom(data.totals.refundsTyiyn)} refunded` : undefined} />
            <Tile label="Trips" value={data.totals.trips.toLocaleString('ru-RU')} metric="trips" totals={data.totals} previous={data.previous}
              note={`${data.totals.cancelled} bookings cancelled`} />
            <Tile label="Average trip" value={formatSom(roundSom(data.totals.avgTripPriceTyiyn))} metric="avgTripPriceTyiyn" totals={data.totals} previous={data.previous}
              note={`${formatDuration(data.totals.avgTripSeconds)} long`} />
            <Tile label="Fleet utilization" value={`${data.totals.utilizationPercent}%`} metric="utilizationPercent" totals={data.totals} previous={data.previous}
              note="of the time, cars were with a customer" />
            <Tile label="Active customers" value={String(data.totals.activeCustomers)} metric="activeCustomers" totals={data.totals} previous={data.previous}
              note={`${data.totals.newCustomers} signed up`} />
            <Tile label="Distance" value={`${data.totals.distanceKm.toLocaleString('ru-RU')} km`} metric="distanceKm" totals={data.totals} previous={data.previous} />
            <div className="tile">
              <span className="tile-label">Fines collected</span>
              <span className="tile-value">{formatSom(roundSom(data.totals.finesTyiyn))}</span>
              <span className="muted small">not part of revenue</span>
            </div>
            <div className="tile">
              <span className="tile-label">Owed by customers</span>
              <span className={`tile-value ${data.outstandingDebtTyiyn > 0 ? 'danger-text' : ''}`}>{formatSom(roundSom(data.outstandingDebtTyiyn))}</span>
              <span className="muted small">trips and fines, right now</span>
            </div>
          </div>
          <p className="muted small">Arrows compare with the {days} days before.</p>

          <div className="charts">
            <section className="card stack">
              <h2>Trips per day</h2>
              <ColumnChart
                ariaLabel="Completed trips per day"
                columns={data.days.map((d) => ({ label: dayLabel.format(asDate(d.date)), title: dayTitle.format(asDate(d.date)), value: d.trips }))}
                format={(v) => `${v} trips`}
              />
            </section>
            <section className="card stack">
              <h2>Revenue per day</h2>
              <ColumnChart
                ariaLabel="Revenue per day in som"
                columns={data.days.map((d) => ({ label: dayLabel.format(asDate(d.date)), title: dayTitle.format(asDate(d.date)), value: Math.round(d.revenueTyiyn / 100) }))}
                format={som}
              />
            </section>
            <section className="card stack">
              <h2>When trips start</h2>
              <ColumnChart
                ariaLabel="Trips started in each hour of the day"
                columns={data.tripStartsByHour.map((n, hour) => ({ label: String(hour), title: `${hour}:00–${hour}:59`, value: n }))}
                format={(v) => `${v} trips`}
              />
            </section>
            <section className="card flush">
              <h2 className="pad-h">By car class</h2>
              <table>
                <thead>
                  <tr>
                    <th>Class</th>
                    <th className="num">Cars</th>
                    <th className="num">Trips</th>
                    <th className="num">Revenue</th>
                    <th className="num">Avg trip</th>
                  </tr>
                </thead>
                <tbody>
                  {data.classes.map((c) => (
                    <tr key={c.class}>
                      <td>{c.class}</td>
                      <td className="num">{c.cars}</td>
                      <td className="num">{c.trips}</td>
                      <td className="num">{formatSom(c.revenueTyiyn)}</td>
                      <td className="num">{formatSom(c.avgTripPriceTyiyn)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </section>
          </div>

          <h2>Cars</h2>
          <div className="card flush">
            <table>
              <thead>
                <tr>
                  <th>Car</th>
                  <th>Class</th>
                  <th className="num">Trips</th>
                  <th className="num">With customers</th>
                  <th className="num">Utilization</th>
                  <th className="num">Revenue</th>
                </tr>
              </thead>
              <tbody>
                {data.cars.map((c) => (
                  <tr key={c.carId}>
                    <td>
                      {c.plateNumber} <span className="muted small">{c.model}</span>
                    </td>
                    <td>{c.class}</td>
                    <td className="num">{c.trips}</td>
                    <td className="num">{formatHours(c.rentedSeconds)}</td>
                    <td className="num">
                      <span className="meter" aria-hidden>
                        <span style={{ width: `${Math.min(100, c.utilizationPercent)}%` }} />
                      </span>
                      {c.utilizationPercent}%
                    </td>
                    <td className="num">{formatSom(c.revenueTyiyn)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>

          <details className="card">
            <summary>Day by day (table)</summary>
            <table>
              <thead>
                <tr>
                  <th>Day</th>
                  <th className="num">Trips</th>
                  <th className="num">Cancelled</th>
                  <th className="num">Revenue</th>
                  <th className="num">New customers</th>
                </tr>
              </thead>
              <tbody>
                {data.days.map((d) => (
                  <tr key={d.date}>
                    <td>{dayTitle.format(asDate(d.date))}</td>
                    <td className="num">{d.trips}</td>
                    <td className="num">{d.cancelled}</td>
                    <td className="num">{formatSom(d.revenueTyiyn)}</td>
                    <td className="num">{d.newCustomers}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </details>
        </>
      )}
    </div>
  )
}

/** A headline number with its change against the previous period of the same length. */
function Tile(props: {
  label: string
  value: string
  metric: keyof ReportTotals
  totals: ReportTotals
  previous: ReportTotals
  note?: string
}) {
  const now = props.totals[props.metric]
  const before = props.previous[props.metric]
  const change = before === 0 ? null : ((now - before) / before) * 100
  return (
    <div className="tile">
      <span className="tile-label">{props.label}</span>
      <span className="tile-value">{props.value}</span>
      <span className="small">
        {change === null ? (
          <span className="muted">{now > 0 ? 'new' : '—'}</span>
        ) : (
          <span className={change > 0.05 ? 'up' : change < -0.05 ? 'down' : 'muted'} title="Compared with the previous period">
            {change > 0.05 ? '▲' : change < -0.05 ? '▼' : '='} {Math.abs(change).toFixed(change !== 0 && Math.abs(change) < 10 ? 1 : 0)}%
          </span>
        )}
        {props.note && <span className="muted"> · {props.note}</span>}
      </span>
    </div>
  )
}

function formatHours(seconds: number) {
  const hours = seconds / 3600
  return hours >= 10 ? `${Math.round(hours)} h` : `${hours.toFixed(1)} h`
}

/** Headline tiles show whole som; the tables keep the exact amounts. */
const roundSom = (tyiyn: number) => Math.round(tyiyn / 100) * 100
