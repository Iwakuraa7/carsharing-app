import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useCallback, useEffect, useRef, useState } from 'react';
import { ActivityIndicator, Pressable, StyleSheet, View } from 'react-native';
import { useRouter } from 'expo-router';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import { BILLING_KEY, cardLabel, getBilling } from '@/api/billing';
import { getNearbyCars, getZones, MAX_RADIUS_METERS, type Car } from '@/api/cars';
import { ApiError, errorMessage } from '@/api/client';
import { useLive } from '@/api/live';
import {
  ACTIVE_RENTAL_KEY,
  ACTIVE_STATUSES,
  cancelRental,
  drive,
  finishRental,
  getActiveRental,
  getRental,
  park,
  reserveCar,
  startInspection,
  type Rental,
  type RentalCar,
} from '@/api/rentals';
import { CarCard, type CarCardPayment } from '@/components/car-card';
import { CarMap, type CarMapHandle } from '@/components/car-map';
import { RentalPanel, type RentalAction } from '@/components/rental-panel';
import { RentalSummary } from '@/components/rental-summary';
import { ThemedText } from '@/components/themed-text';
import { Notice } from '@/components/ui/notice';
import { BottomTabInset, Spacing } from '@/constants/theme';
import { useTheme } from '@/hooks/use-theme';
import { useUserLocation } from '@/hooks/use-user-location';
import { useSession } from '@/auth/session';
import { confirm } from '@/utils/confirm';
import { BISHKEK_CENTER, distanceMeters, type LngLat } from '@/utils/geo';

/** Where the cars are searched: the visible part of the map. Rounded so tiny pans reuse the cache. */
interface SearchArea {
  center: LngLat;
  radius: number;
}

const round = (value: number, step: number) => Math.round(value / step) * step;

export default function MapScreen() {
  const theme = useTheme();
  const insets = useSafeAreaInsets();
  const queryClient = useQueryClient();
  const router = useRouter();
  const map = useRef<CarMapHandle>(null);
  const location = useUserLocation();
  const userPosition = location.status === 'ready' ? location.position : null;

  const [area, setArea] = useState<SearchArea>({ center: BISHKEK_CENTER, radius: 5_000 });
  const [selectedCarId, setSelectedCarId] = useState<string | null>(null);
  const [summary, setSummary] = useState<Rental | null>(null);
  const [busy, setBusy] = useState<RentalAction | null>(null);
  const [rentalError, setRentalError] = useState<string | null>(null);

  // ---- The rental in progress ----
  // Changes made elsewhere (expiry, an operator, the car moving) arrive over the live connection; polling is
  // only a fallback for when it is down.
  const live = useLive((s) => s.connected);
  const active = useQuery({
    queryKey: ACTIVE_RENTAL_KEY,
    queryFn: getActiveRental,
    refetchInterval: live ? 60_000 : 5_000,
  });
  const rental = active.data ?? null;

  // A rental can end without us: the reservation expired, or an operator ended it. Show why.
  const lastRentalId = useRef<string | null>(null);
  const endedHere = useRef<string | null>(null);
  useEffect(() => {
    if (rental) {
      lastRentalId.current = rental.id;
      return;
    }
    const id = lastRentalId.current;
    if (!id || active.data === undefined) return;
    lastRentalId.current = null;
    if (endedHere.current === id) return;
    getRental(id)
      .then(setSummary)
      .catch(() => {});
    queryClient.invalidateQueries({ queryKey: BILLING_KEY });
  }, [rental, active.data, queryClient]);

  // Show the rented car when a rental appears (also after reopening the app mid-trip).
  const flewToRental = useRef<string | null>(null);
  useEffect(() => {
    if (rental && flewToRental.current !== rental.id) {
      flewToRental.current = rental.id;
      map.current?.flyTo([rental.car.longitude, rental.car.latitude], 15);
    }
  }, [rental]);

  // ---- Free cars around the visible area (not needed during a rental) ----

  const zones = useQuery({ queryKey: ['zones'], queryFn: getZones, staleTime: 60 * 60_000 });

  // The main card and any unpaid trip decide what the car card's button does.
  const billing = useQuery({ queryKey: BILLING_KEY, queryFn: getBilling, staleTime: 30_000 });
  const mainCard = billing.data?.cards.find((card) => card.isDefault) ?? billing.data?.cards[0];
  const carCardPayment: CarCardPayment | null = billing.data
    ? {
        card: mainCard ? cardLabel(mainCard) : null,
        depositTyiyn: billing.data.depositTyiyn,
        amountDueTyiyn: billing.data.amountDueTyiyn,
      }
    : null;
  const openPayment = () => router.navigate('/account');
  const blockReason = useSession((state) => (state.user?.isBlocked ? (state.user.blockReason ?? '') : null));
  const cars = useQuery({
    queryKey: ['cars', area.center[0], area.center[1], area.radius],
    queryFn: () => getNearbyCars(area.center[1], area.center[0], area.radius),
    placeholderData: keepPreviousData, // keep the markers on screen while the map moves
    refetchInterval: live ? 120_000 : 15_000, // other people take cars; live updates say when
    enabled: !rental,
  });

  // Fly to the user the first time we learn where they are (unless a rental is showing).
  const flewToUser = useRef(false);
  useEffect(() => {
    if (userPosition && !flewToUser.current) {
      flewToUser.current = true;
      if (!lastRentalId.current) map.current?.flyTo(userPosition);
    }
  }, [userPosition]);

  const onRegionChange = useCallback((center: LngLat, radius: number) => {
    setArea({
      center: [round(center[0], 0.002), round(center[1], 0.002)],
      radius: Math.min(MAX_RADIUS_METERS, Math.max(1_000, round(radius * 1.2, 500))),
    });
  }, []);

  const carList = cars.data ?? [];
  // If someone else books the selected car, it disappears from the list and the card closes.
  const selectedCar = carList.find((car) => car.id === selectedCarId) ?? null;

  // ---- Actions ----

  const reserve = useMutation({
    mutationFn: reserveCar,
    onSuccess: (booked) => {
      queryClient.setQueryData(ACTIVE_RENTAL_KEY, booked);
      setSelectedCarId(null);
      setRentalError(null);
    },
    onError: (error) => {
      queryClient.invalidateQueries({ queryKey: ['cars'] }); // the car may be gone
      if (error instanceof ApiError && error.status === 402) queryClient.invalidateQueries({ queryKey: BILLING_KEY });
    },
  });

  const selectCar = (id: string | null) => {
    reserve.reset();
    setSelectedCarId(id);
  };

  async function onRentalAction(action: RentalAction) {
    if (!rental) return;

    if (
      action === 'finish' &&
      !(await confirm('End the trip?', 'Take your things and close all doors. The car will lock.', 'End trip'))
    )
      return;
    if (
      action === 'cancel' &&
      !(await confirm(
        'Cancel the booking?',
        rental.status === 'Inspection' ? 'The car will be locked again.' : 'The car will be free for others.',
        'Cancel booking',
        true,
      ))
    )
      return;

    const position = userPosition ? { latitude: userPosition[1], longitude: userPosition[0] } : null;
    const run: Record<RentalAction, () => Promise<Rental>> = {
      inspect: () => startInspection(rental.id, position),
      drive: () => drive(rental.id),
      park: () => park(rental.id),
      finish: () => finishRental(rental.id),
      cancel: () => cancelRental(rental.id),
    };

    setBusy(action);
    setRentalError(null);
    try {
      const updated = await run[action]();
      if (ACTIVE_STATUSES.includes(updated.status)) {
        queryClient.setQueryData(ACTIVE_RENTAL_KEY, updated);
      } else {
        endedHere.current = updated.id;
        queryClient.setQueryData(ACTIVE_RENTAL_KEY, null);
        setSummary(updated);
        queryClient.invalidateQueries({ queryKey: ['cars'] });
        queryClient.invalidateQueries({ queryKey: BILLING_KEY });
      }
    } catch (error) {
      setRentalError(errorMessage(error));
      queryClient.invalidateQueries({ queryKey: ACTIVE_RENTAL_KEY });
    } finally {
      setBusy(null);
    }
  }

  // ---- Map content ----

  const mapCars = rental ? [toMapCar(rental.car)] : carList;
  const highlighted = rental ? rental.car.id : (selectedCar?.id ?? null);

  return (
    <View style={styles.screen}>
      <CarMap
        ref={map}
        initialCenter={BISHKEK_CENTER}
        cars={mapCars}
        zones={zones.data ?? []}
        selectedCarId={highlighted}
        showUserLocation={userPosition !== null}
        onSelectCar={rental ? () => {} : selectCar}
        onRegionChange={onRegionChange}
      />

      <View style={[styles.top, { top: insets.top + Spacing.two }]} pointerEvents="box-none">
        {!rental && (
          <View style={[styles.pill, { backgroundColor: theme.background }]}>
            {cars.isFetching && !cars.data ? (
              <ActivityIndicator size="small" />
            ) : (
              <ThemedText type="smallBold">{carsLabel(carList.length)}</ThemedText>
            )}
          </View>
        )}
        {blockReason !== null && !rental && (
          <Notice
            tone="danger"
            title="Your account is blocked"
            message={`${blockReason} You can't book cars until support unblocks it.`.trim()}
          />
        )}
        {cars.isError && !rental && <Notice tone="danger" message={errorMessage(cars.error)} />}
        {location.status === 'denied' && (
          <Notice message="Allow location access to see the cars closest to you." />
        )}
      </View>

      <View
        style={[styles.bottom, { bottom: BottomTabInset + insets.bottom + Spacing.two }]}
        pointerEvents="box-none">
        {userPosition && !selectedCar && !summary && (
          <Pressable
            accessibilityRole="button"
            accessibilityLabel="Show my location"
            onPress={() => map.current?.flyTo(userPosition, 15)}
            style={[styles.locate, { backgroundColor: theme.background }]}>
            <ThemedText style={{ color: theme.tint, fontSize: 22 }}>◎</ThemedText>
          </Pressable>
        )}

        {summary ? (
          <RentalSummary
            rental={summary}
            onOpenPayment={() => {
              setSummary(null);
              openPayment();
            }}
            onClose={() => setSummary(null)}
          />
        ) : rental ? (
          <RentalPanel
            rental={rental}
            receivedAt={active.dataUpdatedAt}
            busy={busy}
            error={rentalError}
            onAction={onRentalAction}
            onReportDamage={() =>
              router.push({
                pathname: '/report-damage',
                params: { rentalId: rental.id, during: rental.status === 'Inspection' ? 'inspection' : 'trip' },
              })
            }
          />
        ) : (
          selectedCar && (
            <CarCard
              car={selectedCar}
              distance={userPosition ? distanceMeters(userPosition, [selectedCar.longitude, selectedCar.latitude]) : null}
              booking={reserve.isPending}
              error={reserve.isError ? errorMessage(reserve.error) : null}
              payment={carCardPayment}
              onBook={() => reserve.mutate(selectedCar.id)}
              onOpenPayment={openPayment}
              onClose={() => selectCar(null)}
            />
          )
        )}
      </View>
    </View>
  );
}

/** The rented car in the shape the map draws. */
function toMapCar(car: RentalCar): Car {
  return {
    ...car,
    year: 0,
    distanceMeters: null,
    drivingRateTyiynPerMinute: 0,
    parkingRateTyiynPerMinute: 0,
  };
}

function carsLabel(count: number) {
  if (count === 0) return 'No free cars here';
  return count === 1 ? '1 car nearby' : `${count} cars nearby`;
}

const styles = StyleSheet.create({
  screen: { flex: 1 },
  top: { position: 'absolute', left: Spacing.three, right: Spacing.three, alignItems: 'center', gap: Spacing.two },
  pill: {
    paddingHorizontal: Spacing.three,
    paddingVertical: Spacing.two,
    borderRadius: 999,
    minHeight: 36,
    justifyContent: 'center',
    boxShadow: '0 2px 12px rgba(0, 0, 0, 0.15)',
  },
  bottom: { position: 'absolute', left: Spacing.three, right: Spacing.three, gap: Spacing.two },
  locate: {
    alignSelf: 'flex-end',
    width: 48,
    height: 48,
    borderRadius: 24,
    alignItems: 'center',
    justifyContent: 'center',
    boxShadow: '0 2px 12px rgba(0, 0, 0, 0.2)',
  },
});
