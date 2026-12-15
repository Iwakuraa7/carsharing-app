import type { Ref } from 'react';

import type { Car, Zone } from '@/api/cars';
import type { LngLat } from '@/utils/geo';

// Shared by car-map.tsx (phones) and car-map.web.tsx (browser). It must not live in either of them:
// on web, "./car-map" resolves to car-map.web.tsx, so the web file can't import from it.

export interface CarMapHandle {
  flyTo(center: LngLat, zoom?: number): void;
}

export interface CarMapProps {
  ref?: Ref<CarMapHandle>;
  initialCenter: LngLat;
  cars: Car[];
  zones: Zone[];
  selectedCarId: string | null;
  showUserLocation: boolean;
  onSelectCar(id: string | null): void;
  /** Called after the user stops moving the map, with the radius that covers the visible area. */
  onRegionChange(center: LngLat, radiusMeters: number): void;
}

export const CLASS_COLORS = {
  Economy: '#208AEF',
  Comfort: '#6E56CF',
  Electric: '#1E8E3E',
} as const;
