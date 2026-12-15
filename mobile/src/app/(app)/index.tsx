import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useCallback, useEffect, useRef, useState } from 'react';
import { ActivityIndicator, Pressable, StyleSheet, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import { getNearbyCars, getZones, MAX_RADIUS_METERS } from '@/api/cars';
import { errorMessage } from '@/api/client';
import { CarCard } from '@/components/car-card';
import { CarMap, type CarMapHandle } from '@/components/car-map';
import { ThemedText } from '@/components/themed-text';
import { Notice } from '@/components/ui/notice';
import { BottomTabInset, Spacing } from '@/constants/theme';
import { useUserLocation } from '@/hooks/use-user-location';
import { useTheme } from '@/hooks/use-theme';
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
  const map = useRef<CarMapHandle>(null);
  const location = useUserLocation();
  const userPosition = location.status === 'ready' ? location.position : null;

  const [area, setArea] = useState<SearchArea>({ center: BISHKEK_CENTER, radius: 5_000 });
  const [selectedCarId, setSelectedCarId] = useState<string | null>(null);

  const zones = useQuery({ queryKey: ['zones'], queryFn: getZones, staleTime: 60 * 60_000 });
  const cars = useQuery({
    queryKey: ['cars', area.center[0], area.center[1], area.radius],
    queryFn: () => getNearbyCars(area.center[1], area.center[0], area.radius),
    placeholderData: keepPreviousData, // keep the markers on screen while the map moves
    refetchInterval: 15_000, // other people take cars; keep the map fresh
  });

  // Fly to the user the first time we learn where they are.
  const flewToUser = useRef(false);
  useEffect(() => {
    if (userPosition && !flewToUser.current) {
      flewToUser.current = true;
      map.current?.flyTo(userPosition);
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

  return (
    <View style={styles.screen}>
      <CarMap
        ref={map}
        initialCenter={BISHKEK_CENTER}
        cars={carList}
        zones={zones.data ?? []}
        selectedCarId={selectedCar?.id ?? null}
        showUserLocation={userPosition !== null}
        onSelectCar={setSelectedCarId}
        onRegionChange={onRegionChange}
      />

      <View style={[styles.top, { top: insets.top + Spacing.two }]} pointerEvents="box-none">
        <View style={[styles.pill, { backgroundColor: theme.background }]}>
          {cars.isFetching && !cars.data ? (
            <ActivityIndicator size="small" />
          ) : (
            <ThemedText type="smallBold">{carsLabel(carList.length)}</ThemedText>
          )}
        </View>
        {cars.isError && <Notice tone="danger" message={errorMessage(cars.error)} />}
        {location.status === 'denied' && (
          <Notice message="Allow location access to see the cars closest to you." />
        )}
      </View>

      <View
        style={[styles.bottom, { bottom: BottomTabInset + insets.bottom + Spacing.two }]}
        pointerEvents="box-none">
        {userPosition && !selectedCar && (
          <Pressable
            accessibilityRole="button"
            accessibilityLabel="Show my location"
            onPress={() => map.current?.flyTo(userPosition, 15)}
            style={[styles.locate, { backgroundColor: theme.background }]}>
            <ThemedText style={{ color: theme.tint, fontSize: 22 }}>◎</ThemedText>
          </Pressable>
        )}
        {selectedCar && (
          <CarCard
            car={selectedCar}
            distance={userPosition ? distanceMeters(userPosition, [selectedCar.longitude, selectedCar.latitude]) : null}
            onClose={() => setSelectedCarId(null)}
          />
        )}
      </View>
    </View>
  );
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
