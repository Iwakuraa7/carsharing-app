import { StyleSheet, View } from 'react-native';

import type { Car } from '@/api/cars';
import { CLASS_COLORS } from '@/components/car-map-shared';
import { ThemedText } from '@/components/themed-text';
import { Button } from '@/components/ui/button';
import { Notice } from '@/components/ui/notice';
import { Spacing } from '@/constants/theme';
import { useTheme } from '@/hooks/use-theme';
import { formatDistance, walkingMinutes } from '@/utils/geo';
import { formatSom } from '@/utils/rental';

type CarCardProps = {
  car: Car;
  /** Distance from the user, if their location is known. */
  distance: number | null;
  booking: boolean;
  error: string | null;
  /** The customer's main card and debts, or null while loading. */
  payment: CarCardPayment | null;
  onBook(): void;
  /** Opens Account → Payment (to add a card or pay an unpaid trip). */
  onOpenPayment(): void;
  onClose(): void;
};

export interface CarCardPayment {
  /** "Visa •• 4242", or null if the customer has no card. */
  card: string | null;
  depositTyiyn: number;
  amountDueTyiyn: number;
}

/** Bottom card for the car tapped on the map. */
export function CarCard({ car, distance, booking, error, payment, onBook, onOpenPayment, onClose }: CarCardProps) {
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

      <ThemedText type="small" themeColor="textSecondary">
        {`${formatSom(car.drivingRateTyiynPerMinute)}/min driving · ${formatSom(car.parkingRateTyiynPerMinute)}/min parked. ` +
          'Booking is free for 15 minutes.'}
      </ThemedText>

      {payment?.card && payment.amountDueTyiyn === 0 && (
        <ThemedText type="small" themeColor="textSecondary">
          {`${formatSom(payment.depositTyiyn)} will be held on ${payment.card} and released after the trip.`}
        </ThemedText>
      )}

      {error && <Notice tone="danger" message={error} />}
      {payment && payment.amountDueTyiyn > 0 ? (
        <Button title={`Pay the unpaid trip (${formatSom(payment.amountDueTyiyn)})`} onPress={onOpenPayment} />
      ) : payment && !payment.card ? (
        <Button title="Add a card to book" onPress={onOpenPayment} />
      ) : (
        <Button title="Book" loading={booking} disabled={!payment} onPress={onBook} />
      )}
      <Button title="Close" variant="ghost" onPress={onClose} disabled={booking} />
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
