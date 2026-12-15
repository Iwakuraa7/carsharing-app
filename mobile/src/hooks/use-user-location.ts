import * as Location from 'expo-location';
import { useEffect, useState } from 'react';

import type { LngLat } from '@/utils/geo';

export type LocationState =
  | { status: 'loading' }
  | { status: 'denied' }
  | { status: 'ready'; position: LngLat };

/** Asks for the foreground location once and returns the current position (last known first, for speed). */
export function useUserLocation(): LocationState {
  const [state, setState] = useState<LocationState>({ status: 'loading' });

  useEffect(() => {
    let cancelled = false;

    (async () => {
      const { granted } = await Location.requestForegroundPermissionsAsync();
      if (!granted) {
        if (!cancelled) setState({ status: 'denied' });
        return;
      }

      const last = await Location.getLastKnownPositionAsync();
      if (last && !cancelled) setState({ status: 'ready', position: [last.coords.longitude, last.coords.latitude] });

      const current = await Location.getCurrentPositionAsync({ accuracy: Location.Accuracy.Balanced });
      if (!cancelled) setState({ status: 'ready', position: [current.coords.longitude, current.coords.latitude] });
    })().catch(() => {
      if (!cancelled) setState((s) => (s.status === 'loading' ? { status: 'denied' } : s));
    });

    return () => {
      cancelled = true;
    };
  }, []);

  return state;
}
