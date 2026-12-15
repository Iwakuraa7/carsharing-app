import { StyleSheet, View } from 'react-native';

import type { Car } from '@/api/cars';
import { CLASS_COLORS } from '@/components/car-map';
import { ThemedText } from '@/components/themed-text';
import { Button } from '@/components/ui/button';
import { Spacing } from '@/constants/theme';
import { useTheme } from '@/hooks/use-theme';
import { formatDistance, walkingMinutes } from '@/utils/geo';

type CarCardProps = {
  car: Car;
  /** Distance from the user, if their location is known. */
  distance: number | null;
  onClose(): void;
};

/** Bottom card for the car tapped on the map. */
export function CarCard({ car, distance, onClose }: CarCardProps) {
  const theme = useTheme();
  const energyColor = car.energyLevel < 25 ? theme.danger : theme.success;

  return (
    <View style={[styles.card, { backgroundColor: theme.background, borderColor: theme.border }]}>
      <View style={styles.header}>
        <View style={{ flex: 1 }}>
          <ThemedText type="subtitle" numberOfLines={1}>{`${car.make} ${car.model}`}</ThemedText>
          <ThemedText type="small" themeColor="textSecondary">
            {`${car.color} · ${car.year} · ${formatPlate(car.plateNumber)}`}
          </ThemedText>
        </View>
        <View style={[styles.badge, { backgroundColor: CLASS_COLORS[car.class] }]}>
          <ThemedText type="smallBold" style={{ color: '#ffffff' }}>
            {car.class}
          </ThemedText>
        </View>
      </View>

      <View style={styles.stats}>
        <Stat label={car.isElectric ? 'Battery' : 'Fuel'} value={`${car.energyLevel}%`} color={energyColor} />
        <Stat label="Range" value={`~${car.estimatedRangeKm} km`} />
        {distance !== null && (
          <Stat label="Walk" value={`${walkingMinutes(distance)} min`} hint={formatDistance(distance)} />
        )}
      </View>

      <View style={[styles.meter, { backgroundColor: theme.backgroundElement }]}>
        <View style={[styles.meterFill, { width: `${car.energyLevel}%`, backgroundColor: energyColor }]} />
      </View>

      {/* Booking arrives with roadmap step 3 (reservation and rental). */}
      <Button title="Booking comes soon" disabled />
      <Button title="Close" variant="ghost" onPress={onClose} />
    </View>
  );
}

function Stat({ label, value, hint, color }: { label: string; value: string; hint?: string; color?: string }) {
  return (
    <View style={styles.stat}>
      <ThemedText type="small" themeColor="textSecondary">
        {label}
      </ThemedText>
      <ThemedText type="smallBold" style={color ? { color } : undefined}>
        {value}
      </ThemedText>
      {hint && (
        <ThemedText type="small" themeColor="textSecondary">
          {hint}
        </ThemedText>
      )}
    </View>
  );
}

/** "01KG482ABK" -> "01KG 482 ABK" */
function formatPlate(plate: string): string {
  const match = /^(\d{2}KG)(\d{3})([A-Z]{3})$/.exec(plate);
  return match ? `${match[1]} ${match[2]} ${match[3]}` : plate;
}

const styles = StyleSheet.create({
  card: {
    borderRadius: Spacing.four,
    borderWidth: StyleSheet.hairlineWidth,
    padding: Spacing.three,
    gap: Spacing.three,
    boxShadow: '0 4px 24px rgba(0, 0, 0, 0.15)',
  },
  header: { flexDirection: 'row', alignItems: 'flex-start', gap: Spacing.two },
  badge: { borderRadius: Spacing.two, paddingHorizontal: Spacing.two, paddingVertical: Spacing.one },
  stats: { flexDirection: 'row', gap: Spacing.four },
  stat: { gap: Spacing.half },
  meter: { height: 6, borderRadius: 3, overflow: 'hidden' },
  meterFill: { height: '100%', borderRadius: 3 },
});
