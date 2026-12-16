import { useQuery } from '@tanstack/react-query';
import { router } from 'expo-router';
import { StyleSheet, View } from 'react-native';

import { useLive } from '@/api/live';
import { getRental, type Rental } from '@/api/rentals';
import { ThemedText } from '@/components/themed-text';
import { Button } from '@/components/ui/button';
import { Notice } from '@/components/ui/notice';
import { Spacing } from '@/constants/theme';
import { useTheme } from '@/hooks/use-theme';
import { formatDuration, formatSom } from '@/utils/rental';

/** Shown once a rental has ended: the receipt for a trip, or why a booking was cancelled. */
type RentalSummaryProps = {
  rental: Rental;
  /** Opens Account → Payment, to pay a trip the bank refused. */
  onOpenPayment(): void;
  onClose(): void;
};

export function RentalSummary({ rental: ended, onOpenPayment, onClose }: RentalSummaryProps) {
  const theme = useTheme();
  // The payment is usually taken before the response arrives; if not, the live connection says when it is
  // (or, without one, we keep checking).
  const live = useLive((s) => s.connected);
  const latest = useQuery({
    queryKey: ['rental', ended.id],
    queryFn: () => getRental(ended.id),
    initialData: ended,
    refetchInterval: (query) => (query.state.data?.payment.status === 'Pending' && !live ? 3_000 : false),
  });
  const rental = latest.data;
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

      <PaymentLine rental={rental} />
      {rental.payment.status === 'Unpaid' ? (
        <>
          <Button title="Pay now" onPress={onOpenPayment} />
          <Button title="Later" variant="ghost" onPress={onClose} />
        </>
      ) : (
        <Button title="Done" onPress={onClose} />
      )}
      {rental.status === 'Completed' && (
        <Button
          title="Full receipt"
          variant="ghost"
          onPress={() => {
            onClose();
            router.push({ pathname: '/trip/[id]', params: { id: rental.id } });
          }}
        />
      )}
    </View>
  );
}

function PaymentLine({ rental }: { rental: Rental }) {
  const { status, cardLabel, paidTyiyn, amountDueTyiyn } = rental.payment;
  const card = cardLabel ?? 'your card';
  switch (status) {
    case 'Paid':
      return <ThemedText type="small" themeColor="textSecondary">{`Paid ${formatSom(paidTyiyn)} with ${card}.`}</ThemedText>;
    case 'NothingDue':
      return (
        <ThemedText type="small" themeColor="textSecondary">
          {`Nothing to pay. The deposit on ${card} has been released.`}
        </ThemedText>
      );
    case 'Pending':
    case 'Held':
      return <ThemedText type="small" themeColor="textSecondary">{`Taking the payment from ${card}…`}</ThemedText>;
    case 'Unpaid':
      return (
        <Notice
          tone="danger"
          title={`Payment failed: ${formatSom(amountDueTyiyn)} to pay`}
          message={`The bank refused the payment from ${card}. Pay with this or another card to book again.`}
        />
      );
    default:
      return null;
  }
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
