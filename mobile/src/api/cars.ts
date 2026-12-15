import { api } from './client';

export type CarClass = 'Economy' | 'Comfort' | 'Electric';

export interface Car {
  id: string;
  plateNumber: string;
  make: string;
  model: string;
  year: number;
  color: string;
  class: CarClass;
  isElectric: boolean;
  /** Fuel or battery level, 0-100. */
  energyLevel: number;
  estimatedRangeKm: number;
  latitude: number;
  longitude: number;
  /** Distance from the point the cars were searched around, in metres. */
  distanceMeters: number | null;
  drivingRateTyiynPerMinute: number;
  parkingRateTyiynPerMinute: number;
}

export type ZoneType = 'Operating' | 'NoParking';

export interface Zone {
  id: string;
  name: string;
  type: ZoneType;
  /** [longitude, latitude] pairs, closed ring. */
  outline: [number, number][];
}

export const MAX_RADIUS_METERS = 30_000;

export const getNearbyCars = (latitude: number, longitude: number, radiusMeters: number) =>
  api<Car[]>(
    `/api/cars?lat=${latitude.toFixed(5)}&lng=${longitude.toFixed(5)}&radius=${Math.round(radiusMeters)}`,
  );

export const getZones = () => api<Zone[]>('/api/zones');
