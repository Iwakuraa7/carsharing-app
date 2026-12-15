import type { CarStatus } from './api/types'

export const STATUS_COLORS: Record<CarStatus, string> = {
  Available: '#1e8e3e',
  Reserved: '#b26a00',
  InRental: '#208aef',
  Service: '#6e56cf',
  Offline: '#8b8d98',
}
