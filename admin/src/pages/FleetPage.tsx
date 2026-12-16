import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router-dom'

import { errorMessage } from '../api/client'
import { useLive } from '../api/live'
import { getFleet, getZones, sendCarCommand, setServiceMode } from '../api/endpoints'
import {
  CAR_STATUS_LABELS,
  CAR_STATUSES,
  RENTAL_STATUS_LABELS,
  type AdminCar,
  type CarCommand,
  type CarStatus,
} from '../api/types'
import { FleetMap } from '../components/FleetMap'
import { STATUS_COLORS } from '../fleet'
import { formatDateTime, formatPhone } from '../format'

/** Live map of every car, with a list and remote controls for the selected one. */
export function FleetPage() {
  const [params, setParams] = useSearchParams()
  const statusFilter = params.get('status') as CarStatus | null
  const selectedId = params.get('car')

  // Positions stream in over the live connection; polling only covers for it when it is down.
  const live = useLive()
  const fleet = useQuery({ queryKey: ['fleet'], queryFn: getFleet, refetchInterval: live ? 60_000 : 5_000 })
  const zones = useQuery({ queryKey: ['zones'], queryFn: getZones, staleTime: Infinity })

  const cars = fleet.data ?? []
  const visible = statusFilter ? cars.filter((car) => car.status === statusFilter) : cars
  const selected = cars.find((car) => car.id === selectedId) ?? null

  const update = (changes: Record<string, string | null>) => {
    const next = new URLSearchParams(params)
    for (const [key, value] of Object.entries(changes)) {
      if (value) next.set(key, value)
      else next.delete(key)
    }
    setParams(next, { replace: true })
  }

  const counts = Object.fromEntries(
    CAR_STATUSES.map((status) => [status, cars.filter((car) => car.status === status).length]),
  ) as Record<CarStatus, number>

  return (
    <div className="stack">
      <div className="row between wrap">
        <h1>Fleet</h1>
        <div className="segmented" role="tablist">
          <button className={statusFilter ? '' : 'active'} onClick={() => update({ status: null })}>
            All {cars.length}
          </button>
          {CAR_STATUSES.map((status) => (
            <button
              key={status}
              className={statusFilter === status ? 'active' : ''}
              onClick={() => update({ status })}>
              <span className="dot" style={{ background: STATUS_COLORS[status] }} />
              {CAR_STATUS_LABELS[status]} {counts[status]}
            </button>
          ))}
        </div>
      </div>

      {fleet.isError && <div className="notice danger">{errorMessage(fleet.error)}</div>}

      <div className="fleet">
        <FleetMap
          cars={visible}
          zones={zones.data ?? []}
          selectedId={selectedId}
          onSelect={(id) => update({ car: id })}
        />

        <aside className="card flush fleet-side">
          {selected ? (
            <CarPanel car={selected} onClose={() => update({ car: null })} />
          ) : (
            <CarList cars={visible} loading={fleet.isPending} onSelect={(id) => update({ car: id })} />
          )}
        </aside>
      </div>
    </div>
  )
}

function CarList({ cars, loading, onSelect }: { cars: AdminCar[]; loading: boolean; onSelect(id: string): void }) {
  if (loading) return <p className="muted pad">Loading…</p>
  if (cars.length === 0) return <p className="muted pad">No cars with this status.</p>

  return (
    <ul className="car-list">
      {cars.map((car) => (
        <li key={car.id}>
          <button onClick={() => onSelect(car.id)}>
            <span className="dot" style={{ background: STATUS_COLORS[car.status] }} />
            <span className="grow">
              <strong>{car.plateNumber}</strong>
              <span className="muted small">
                {' '}
                {car.make} {car.model}
              </span>
            </span>
            <span className={car.energyLevel < 25 ? 'danger-text small' : 'muted small'}>{car.energyLevel}%</span>
          </button>
        </li>
      ))}
    </ul>
  )
}

function CarPanel({ car, onClose }: { car: AdminCar; onClose(): void }) {
  const queryClient = useQueryClient()

  const replaceCar = (updated: AdminCar) =>
    queryClient.setQueryData<AdminCar[]>(['fleet'], (old) => old?.map((c) => (c.id === updated.id ? updated : c)))

  const service = useMutation({
    mutationFn: (inService: boolean) => setServiceMode(car.id, inService),
    onSuccess: replaceCar,
  })
  const command = useMutation({
    mutationFn: (cmd: CarCommand) => sendCarCommand(car.id, cmd),
    onSuccess: replaceCar,
  })

  const busy = service.isPending || command.isPending
  const withCustomer = car.status === 'Reserved' || car.status === 'InRental'
  const error = service.error ?? command.error

  return (
    <div className="stack pad">
      <div className="row between">
        <div>
          <h2>{car.plateNumber}</h2>
          <p className="muted small">
            {car.make} {car.model} · {car.year} · {car.color}
          </p>
        </div>
        <button className="btn ghost" onClick={onClose} aria-label="Close">
          ✕
        </button>
      </div>

      <span className="badge" style={{ color: STATUS_COLORS[car.status], alignSelf: 'flex-start' }}>
        {CAR_STATUS_LABELS[car.status]}
      </span>

      <dl className="facts">
        <div>
          <dt>{car.isElectric ? 'Battery' : 'Fuel'}</dt>
          <dd>
            {car.energyLevel}% · ~{car.estimatedRangeKm} km
          </dd>
        </div>
        <div>
          <dt>Odometer</dt>
          <dd>{car.odometerKm.toLocaleString('ru-RU')} km</dd>
        </div>
        <div>
          <dt>Doors</dt>
          <dd>{car.isLocked ? 'Locked' : 'Unlocked'}</dd>
        </div>
        <div>
          <dt>Engine</dt>
          <dd>{car.isEngineEnabled ? 'Enabled' : 'Immobilised'}</dd>
        </div>
        <div>
          <dt>Telematics</dt>
          <dd>{car.telematicsId}</dd>
        </div>
        <div>
          <dt>Last report</dt>
          <dd>{formatDateTime(car.lastSeenAt)}</dd>
        </div>
      </dl>

      {car.activeRental && (
        <div className="notice">
          <strong>{RENTAL_STATUS_LABELS[car.activeRental.status]}</strong> by{' '}
          {car.activeRental.userName ?? formatPhone(car.activeRental.userPhone)}
          {car.activeRental.userName && <span className="muted"> · {formatPhone(car.activeRental.userPhone)}</span>}
          <div className="small muted">
            Remote controls are disabled while a customer has the car.{' '}
            <Link to="/rentals?filter=Active">Open rentals</Link>
          </div>
        </div>
      )}
      {error && <div className="notice danger">{errorMessage(error)}</div>}

      <div className="row wrap">
        <button
          className="btn"
          disabled={busy || withCustomer}
          onClick={() => command.mutate(car.isLocked ? 'Unlock' : 'Lock')}>
          {car.isLocked ? 'Unlock doors' : 'Lock doors'}
        </button>
        <button
          className="btn"
          disabled={busy || withCustomer}
          onClick={() => command.mutate(car.isEngineEnabled ? 'DisableEngine' : 'EnableEngine')}>
          {car.isEngineEnabled ? 'Immobilise engine' : 'Enable engine'}
        </button>
      </div>

      {car.status === 'Service' ? (
        <button className="btn primary" disabled={busy} onClick={() => service.mutate(false)}>
          Make available again
        </button>
      ) : (
        <button
          className="btn"
          disabled={busy || withCustomer || car.status === 'Offline'}
          onClick={() => service.mutate(true)}>
          Take out for service
        </button>
      )}
    </div>
  )
}
