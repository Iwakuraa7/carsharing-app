import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr'
import { useQueryClient, type QueryClient } from '@tanstack/react-query'
import { useEffect, useSyncExternalStore } from 'react'

import { freshAccessToken } from './client'
import type { AdminCar, CarStatus } from './types'

// ---- Connection state, for the "Live" badge and for pages to poll only when it is down ----

let connected = false
const listeners = new Set<() => void>()

function setConnected(value: boolean) {
  if (connected === value) return
  connected = value
  for (const listener of listeners) listener()
}

export function useLive() {
  return useSyncExternalStore(
    (listener) => {
      listeners.add(listener)
      return () => listeners.delete(listener)
    },
    () => connected,
  )
}

// ---- Events (backend: LiveEvents.cs) ----

/** The live part of a car, sent after every telemetry round. */
interface CarLive {
  id: string
  status: CarStatus
  latitude: number
  longitude: number
  energyLevel: number
  estimatedRangeKm: number
  odometerKm: number
  isLocked: boolean
  isEngineEnabled: boolean
  lastSeenAt: string | null
}

/**
 * Keeps a SignalR connection to /hubs/fleet while an operator is signed in: cars move on the fleet map as
 * they report in, and the rentals, payments and verification lists refresh when something changes.
 */
export function useLiveUpdates(enabled: boolean) {
  const queryClient = useQueryClient()

  useEffect(() => {
    if (!enabled) return
    const hub = new HubConnectionBuilder()
      .withUrl('/hubs/fleet', { accessTokenFactory: async () => (await freshAccessToken()) ?? '' })
      .withAutomaticReconnect([0, 2_000, 5_000, 10_000, 30_000])
      .configureLogging(LogLevel.None)
      .build()
    let stopped = false
    let retry: ReturnType<typeof setTimeout> | undefined

    hub.on('carsChanged', (cars: CarLive[]) => mergeCars(queryClient, cars))
    hub.on('rentalChanged', (event: { rentalId: string; userId: string }) => {
      queryClient.invalidateQueries({ queryKey: ['rentals'] })
      queryClient.invalidateQueries({ queryKey: ['rental', event.rentalId] })
      queryClient.invalidateQueries({ queryKey: ['customers'] })
      queryClient.invalidateQueries({ queryKey: ['customer', event.userId] })
      queryClient.invalidateQueries({ queryKey: ['report'] })
      queryClient.invalidateQueries({ queryKey: ['payments'] })
      queryClient.invalidateQueries({ queryKey: ['fleet'] }) // who has which car
    })
    hub.on('fineChanged', (event: { fineId: string; userId: string }) => {
      queryClient.invalidateQueries({ queryKey: ['fines'] })
      queryClient.invalidateQueries({ queryKey: ['customers'] })
      queryClient.invalidateQueries({ queryKey: ['customer', event.userId] })
      queryClient.invalidateQueries({ queryKey: ['damage'] })
      queryClient.invalidateQueries({ queryKey: ['report'] })
      queryClient.invalidateQueries({ queryKey: ['payments'] })
    })
    hub.on('damageChanged', () => queryClient.invalidateQueries({ queryKey: ['damage'] }))
    hub.on('accountChanged', (event: { userId: string }) => {
      queryClient.invalidateQueries({ queryKey: ['users'] })
      queryClient.invalidateQueries({ queryKey: ['user', event.userId] })
      queryClient.invalidateQueries({ queryKey: ['customers'] })
      queryClient.invalidateQueries({ queryKey: ['customer', event.userId] })
    })

    hub.onreconnecting(() => setConnected(false))
    hub.onreconnected(() => {
      setConnected(true)
      queryClient.invalidateQueries() // catch up on anything missed
    })
    hub.onclose(() => {
      setConnected(false)
      if (!stopped) retry = setTimeout(start, 15_000)
    })

    async function start() {
      if (stopped || hub.state !== HubConnectionState.Disconnected) return
      try {
        await hub.start()
        setConnected(true)
      } catch {
        if (!stopped) retry = setTimeout(start, 10_000)
      }
    }
    start()

    return () => {
      stopped = true
      clearTimeout(retry)
      setConnected(false)
      hub.stop()
    }
  }, [enabled, queryClient])
}

/** Updates positions and states in the cached fleet list without reloading it. */
function mergeCars(queryClient: QueryClient, updates: CarLive[]) {
  const cars = queryClient.getQueryData<AdminCar[]>(['fleet'])
  if (!cars) return
  const byId = new Map(updates.map((car) => [car.id, car]))
  let statusChanged = false
  const next = cars.map((car) => {
    const update = byId.get(car.id)
    if (!update) return car
    if (update.status !== car.status) statusChanged = true
    return { ...car, ...update }
  })
  queryClient.setQueryData(['fleet'], next)
  // A car that was just booked or freed also needs its rental info: reload the list for that.
  if (statusChanged) queryClient.invalidateQueries({ queryKey: ['fleet'] })
}
