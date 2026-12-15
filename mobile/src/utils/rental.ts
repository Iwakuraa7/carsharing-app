import type { Rental } from '@/api/rentals';

/** 39000 -> "390 som", 1850 -> "18.50 som" */
export function formatSom(tyiyn: number): string {
  const som = tyiyn / 100;
  return `${Number.isInteger(som) ? som : som.toFixed(2)} som`;
}

/** 75 -> "1:15", 3725 -> "1:02:05" */
export function formatDuration(totalSeconds: number): string {
  const s = Math.max(0, Math.floor(totalSeconds));
  const hours = Math.floor(s / 3600);
  const minutes = Math.floor((s % 3600) / 60);
  const seconds = String(s % 60).padStart(2, '0');
  return hours > 0 ? `${hours}:${String(minutes).padStart(2, '0')}:${seconds}` : `${minutes}:${seconds}`;
}

export interface LiveRental {
  inspectionSeconds: number;
  drivingSeconds: number;
  parkingSeconds: number;
  priceTyiyn: number;
  /** Seconds left of the free reservation (Reserved) or free inspection (Inspection); null otherwise. */
  freeSecondsLeft: number | null;
}

/**
 * The server sends seconds and price as of the moment it answered (`receivedAt`, local clock).
 * Between refreshes we keep counting here, using the same rules as the backend.
 */
export function liveRental(rental: Rental, receivedAt: number, now: number): LiveRental {
  const elapsed = Math.max(0, (now - receivedAt) / 1000);
  // Server time that corresponds to `now` on this phone, so deadlines don't depend on the phone's clock.
  const serverNow = Date.parse(rental.serverTime) + (now - receivedAt);

  let { inspectionSeconds, drivingSeconds, parkingSeconds, priceTyiyn } = rental;
  let freeSecondsLeft: number | null = null;

  switch (rental.status) {
    case 'Reserved':
      freeSecondsLeft = Math.max(0, (Date.parse(rental.reservationExpiresAt) - serverNow) / 1000);
      break;
    case 'Inspection': {
      const freeSeconds = rental.freeInspectionMinutes * 60;
      const billableBefore = Math.max(0, inspectionSeconds - freeSeconds);
      inspectionSeconds += elapsed;
      const billableNow = Math.max(0, inspectionSeconds - freeSeconds);
      priceTyiyn += ((billableNow - billableBefore) * rental.parkingRateTyiynPerMinute) / 60;
      freeSecondsLeft = Math.max(0, freeSeconds - inspectionSeconds);
      break;
    }
    case 'Driving':
      drivingSeconds += elapsed;
      priceTyiyn += (elapsed * rental.drivingRateTyiynPerMinute) / 60;
      break;
    case 'Parked':
      parkingSeconds += elapsed;
      priceTyiyn += (elapsed * rental.parkingRateTyiynPerMinute) / 60;
      break;
  }

  return { inspectionSeconds, drivingSeconds, parkingSeconds, priceTyiyn: Math.round(priceTyiyn), freeSecondsLeft };
}
