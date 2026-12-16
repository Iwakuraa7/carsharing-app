import type { CarClass } from './cars';
import { api } from './client';

export type RentalStatus = 'Reserved' | 'Inspection' | 'Driving' | 'Parked' | 'Completed' | 'Cancelled';
export type CancellationReason = 'ByCustomer' | 'ReservationExpired' | 'ByOperator';
export type PaymentStatus = 'None' | 'Held' | 'Pending' | 'Paid' | 'Unpaid' | 'NothingDue';

/** Where the rental's money stands: the deposit while it runs, then what was taken or is still owed. */
export interface RentalPayment {
  status: PaymentStatus;
  /** "Visa •• 4242" */
  cardLabel: string | null;
  depositTyiyn: number;
  paidTyiyn: number;
  refundedTyiyn: number;
  amountDueTyiyn: number;
}

export interface RentalCar {
  id: string;
  plateNumber: string;
  make: string;
  model: string;
  color: string;
  class: CarClass;
  isElectric: boolean;
  energyLevel: number;
  estimatedRangeKm: number;
  latitude: number;
  longitude: number;
}

/** Seconds and price are as of `serverTime`; the app keeps counting locally between refreshes. */
export interface Rental {
  id: string;
  status: RentalStatus;
  car: RentalCar;
  reservedAt: string;
  reservationExpiresAt: string;
  inspectionStartedAt: string | null;
  freeInspectionEndsAt: string | null;
  drivingStartedAt: string | null;
  phaseStartedAt: string | null;
  endedAt: string | null;
  inspectionSeconds: number;
  drivingSeconds: number;
  parkingSeconds: number;
  drivingRateTyiynPerMinute: number;
  parkingRateTyiynPerMinute: number;
  freeInspectionMinutes: number;
  /** Price so far (final once ended), in tyiyn: 100 tyiyn = 1 som. */
  priceTyiyn: number;
  distanceKm: number | null;
  cancellationReason: CancellationReason | null;
  payment: RentalPayment;
  serverTime: string;
}

export const ACTIVE_STATUSES: RentalStatus[] = ['Reserved', 'Inspection', 'Driving', 'Parked'];

/** React Query key of the customer's current rental (null when there is none). */
export const ACTIVE_RENTAL_KEY = ['rental', 'active'] as const;

/** The current rental, or null (the API answers 204 when there is none). */
export const getActiveRental = async () => (await api<Rental | undefined>('/api/rentals/active')) ?? null;

export const getRental = (id: string) => api<Rental>(`/api/rentals/${id}`);

export const reserveCar = (carId: string) => api<Rental>('/api/rentals', { method: 'POST', body: { carId } });

export const startInspection = (id: string, position: { latitude: number; longitude: number } | null) =>
  api<Rental>(`/api/rentals/${id}/inspection`, { method: 'POST', body: position ?? {} });

export const drive = (id: string) => api<Rental>(`/api/rentals/${id}/drive`, { method: 'POST' });

export const park = (id: string) => api<Rental>(`/api/rentals/${id}/park`, { method: 'POST' });

export const finishRental = (id: string) => api<Rental>(`/api/rentals/${id}/finish`, { method: 'POST' });

export const cancelRental = (id: string) => api<Rental>(`/api/rentals/${id}/cancel`, { method: 'POST' });
