import { StyleSheet, View } from 'react-native';

import type { Rental } from '@/api/rentals';
import { ThemedText } from '@/components/themed-text';
import { Button } from '@/components/ui/button';
import { Spacing } from '@/constants/theme';
import { useTheme } from '@/hooks/use-theme';
import { formatDuration, formatSom } from '@/utils/rental';

/** Shown once a rental has ended: the receipt for a trip, or why a booking was cancelled. */
export function RentalSummary({ rental, onClose }: { rental: Rental; onClose(): void }) {
  const theme = useTheme();
  const { title, message } = describe(rental);
  const tripSeconds = rental.drivingSeconds + rental.parkingSeconds;

  return (
    <View style={[styles.card, { backgroundColor: theme.background, borderColor: theme.border }]}>
      <View style={{ gap: Spacing.one }}>
        <ThemedText type="subtitle">{title}</ThemedText>
        <ThemedText type="small" themeColor="textSecondary">
          {`${rental.car.make} ${rental.car.model} · ${rental.car.plateNumber}`}
        </ThemedText>
      </View>

      {message && <ThemedText type="small">{message}</ThemedText>}

      {(rental.priceTyiyn > 0 || tripSeconds > 0) && (
        <View style={[styles.receipt, { backgroundColor: theme.backgroundElement }]}>
          {rental.drivingSeconds > 0 && (
            <Line label={`Driving · ${formatDuration(rental.drivingSeconds)}`} />
          )}
          {rental.parkingSeconds > 0 && (
            <Line label={`Parked · ${formatDuration(rental.parkingSeconds)}`} />
          )}
          {rental.inspectionSeconds > rental.freeInspectionMinutes * 60 && (
            <Line label={`Inspection over ${rental.freeInspectionMinutes} free min`} />
          )}
          {rental.distanceKm !== null && <Line label={`Distance · ${rental.distanceKm} km`} />}
          <View style={[styles.total, { borderTopColor: theme.border }]}>
            <ThemedText type="smallBold">Total</ThemedText>
            <ThemedText type="subtitle">{formatSom(rental.priceTyiyn)}</ThemedText>
          </View>
        </View>
      )}

      <ThemedText type="small" themeColor="textSecondary">
        Payment by card arrives in the next version; nothing is charged yet.
      </ThemedText>
      <Button title="Done" onPress={onClose} />
    </View>
  );
}

function Line({ label }: { label: string }) {
  return <ThemedText type="small">{label}</ThemedText>;
}

function describe(rental: Rental): { title: string; message: string | null } {
  if (rental.status === 'Completed') return { title: 'Trip finished', message: 'The car is locked. Thank you!' };
  switch (rental.cancellationReason) {
    case 'ReservationExpired':
      return {
        title: 'Reservation expired',
        message: 'The free reservation time ran out, so the car is available to others again.',
      };
    case 'ByOperator':
      return { title: 'Rental ended by support', message: 'Our operator ended this rental. Contact support if this is unexpected.' };
    default:
      return { title: 'Reservation cancelled', message: null };
  }
}

const styles = StyleSheet.create({
  card: {
    borderRadius: Spacing.four,
    borderWidth: StyleSheet.hairlineWidth,
    padding: Spacing.three,
    gap: Spacing.three,
    boxShadow: '0 4px 24px rgba(0, 0, 0, 0.15)',
  },
  receipt: { borderRadius: Spacing.three, padding: Spacing.three, gap: Spacing.one },
  total: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    borderTopWidth: StyleSheet.hairlineWidth,
    marginTop: Spacing.two,
    paddingTop: Spacing.two,
  },
});
