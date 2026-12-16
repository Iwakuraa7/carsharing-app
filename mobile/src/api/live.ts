import { HubConnectionState } from '@microsoft/signalr';
import { useQueryClient, type QueryClient } from '@tanstack/react-query';
import { useEffect } from 'react';
import { AppState } from 'react-native';
import { create } from 'zustand';

import { useSession } from '@/auth/session';

import { BILLING_KEY } from './billing';
import { FINES_KEY } from './fines';
import { createFleetHub } from './fleet-hub';
import { getMe } from './me';
import { ACTIVE_RENTAL_KEY, receiptKey, TRIPS_KEY, type PaymentStatus, type Rental, type RentalStatus } from './rentals';

/** Whether the live connection is up. Screens poll slowly while it is, and fall back to fast polling when not. */
export const useLive = create<{ connected: boolean }>()(() => ({ connected: false }));

// Payloads of the server's events (backend: LiveEvents.cs).
interface RentalChanged {
  rentalId: string;
  carId: string;
  status: RentalStatus;
  paymentStatus: PaymentStatus;
}

interface RentalCarMoved {
  rentalId: string;
  carId: string;
  latitude: number;
  longitude: number;
  energyLevel: number;
  estimatedRangeKm: number;
}

/**
 * Keeps a live connection open while signed in and turns the server's events into cache updates, so the
 * screens change by themselves: the rented car moves on the map, a booking that expired or was ended by an
 * operator closes, a payment result appears, the map loses a car someone else booked.
 */
export function useLiveUpdates() {
  const queryClient = useQueryClient();
  const userId = useSession((s) => s.user?.id);

  useEffect(() => {
    if (!userId) return;
    const hub = createFleetHub();
    let stopped = false;
    let retry: ReturnType<typeof setTimeout> | undefined;

    const refreshCars = debounce(() => queryClient.invalidateQueries({ queryKey: ['cars'] }), 500);

    hub.on('rentalChanged', (event: RentalChanged) => onRentalChanged(queryClient, event));
    hub.on('rentalCarMoved', (event: RentalCarMoved) =>
      queryClient.setQueryData<Rental | null>(ACTIVE_RENTAL_KEY, (rental) =>
        rental && rental.id === event.rentalId
          ? {
              ...rental,
              car: {
                ...rental.car,
                latitude: event.latitude,
                longitude: event.longitude,
                energyLevel: event.energyLevel,
                estimatedRangeKm: event.estimatedRangeKm,
              },
            }
          : rental,
      ),
    );
    hub.on('carStatusChanged', refreshCars);
    // Documents approved or rejected: reload the user, which moves the app to the right screens.
    hub.on('accountChanged', () => getMe().catch(() => {}));
    // A fine was issued, paid or cancelled: it changes what is owed (and may block booking).
    hub.on('fineChanged', () => {
      queryClient.invalidateQueries({ queryKey: BILLING_KEY });
      queryClient.invalidateQueries({ queryKey: FINES_KEY });
      queryClient.invalidateQueries({ queryKey: ['receipt'] });
    });

    hub.onreconnecting(() => useLive.setState({ connected: false }));
    hub.onreconnected(() => {
      useLive.setState({ connected: true });
      queryClient.invalidateQueries(); // catch up on anything missed while offline
    });
    hub.onclose(() => {
      useLive.setState({ connected: false });
      if (!stopped) retry = setTimeout(start, 15_000); // automatic reconnect gave up
    });

    async function start() {
      if (stopped || hub.state !== HubConnectionState.Disconnected) return;
      try {
        await hub.start();
        useLive.setState({ connected: true });
      } catch {
        if (!stopped) retry = setTimeout(start, 10_000); // server down or offline: try again later
      }
    }
    start();

    // Phones suspend sockets in the background; reconnect as soon as the app is opened again.
    const appState = AppState.addEventListener('change', (state) => {
      if (state === 'active') start();
    });

    return () => {
      stopped = true;
      clearTimeout(retry);
      appState.remove();
      useLive.setState({ connected: false });
      hub.stop();
    };
  }, [userId, queryClient]);
}

function onRentalChanged(queryClient: QueryClient, event: RentalChanged) {
  queryClient.invalidateQueries({ queryKey: ACTIVE_RENTAL_KEY });
  queryClient.invalidateQueries({ queryKey: ['rental', event.rentalId] });
  queryClient.invalidateQueries({ queryKey: BILLING_KEY });
  queryClient.invalidateQueries({ queryKey: TRIPS_KEY });
  queryClient.invalidateQueries({ queryKey: receiptKey(event.rentalId) });
}

function debounce(fn: () => void, ms: number) {
  let timer: ReturnType<typeof setTimeout> | undefined;
  return () => {
    clearTimeout(timer);
    timer = setTimeout(fn, ms);
  };
}
