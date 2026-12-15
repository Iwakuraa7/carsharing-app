import { useEffect, useImperativeHandle } from 'react';
import { Pressable, ScrollView, StyleSheet, View } from 'react-native';

import { MAX_RADIUS_METERS } from '@/api/cars';
import { ThemedText } from '@/components/themed-text';
import { Spacing } from '@/constants/theme';
import { useTheme } from '@/hooks/use-theme';

import type { CarMapProps } from './car-map';

export type { CarMapHandle, CarMapProps } from './car-map';
export { CLASS_COLORS } from './car-map';

/**
 * MapLibre has no web build, so in a browser the "map" is a plain list of cars around the city centre.
 * The phone app (development build) shows the real map.
 */
export function CarMap({ ref, initialCenter, cars, selectedCarId, onSelectCar, onRegionChange }: CarMapProps) {
  const theme = useTheme();

  useImperativeHandle(ref, () => ({ flyTo: () => {} }));

  useEffect(() => {
    onRegionChange(initialCenter, MAX_RADIUS_METERS);
  }, [initialCenter, onRegionChange]);

  return (
    <ScrollView style={StyleSheet.absoluteFill} contentContainerStyle={styles.list}>
      <ThemedText type="small" themeColor="textSecondary">
        The map is available in the phone app. In the browser, cars are listed instead.
      </ThemedText>
      {cars.map((car) => (
        <Pressable
          key={car.id}
          onPress={() => onSelectCar(car.id)}
          style={[
            styles.row,
            { backgroundColor: car.id === selectedCarId ? theme.backgroundSelected : theme.backgroundElement },
          ]}>
          <View style={{ flex: 1 }}>
            <ThemedText>{`${car.make} ${car.model}`}</ThemedText>
            <ThemedText type="small" themeColor="textSecondary">
              {car.plateNumber}
            </ThemedText>
          </View>
          <ThemedText type="small">{`${car.energyLevel}%`}</ThemedText>
        </Pressable>
      ))}
    </ScrollView>
  );
}

const styles = StyleSheet.create({
  list: { padding: Spacing.three, paddingTop: 100, paddingBottom: 260, gap: Spacing.two },
  row: { flexDirection: 'row', alignItems: 'center', padding: Spacing.three, borderRadius: Spacing.three },
});
