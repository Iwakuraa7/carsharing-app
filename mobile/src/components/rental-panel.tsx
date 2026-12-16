import { StyleSheet, View } from 'react-native';

import type { Rental } from '@/api/rentals';
import { ThemedText } from '@/components/themed-text';
import { Button } from '@/components/ui/button';
import { Notice } from '@/components/ui/notice';
import { Spacing } from '@/constants/theme';
import { useNow } from '@/hooks/use-now';
import { useTheme } from '@/hooks/use-theme';
import { formatDuration, formatSom, liveRental } from '@/utils/rental';

export type RentalAction = 'inspect' | 'drive' | 'park' | 'finish' | 'cancel';

type RentalPanelProps = {
  rental: Rental;
  /** When `rental` was received (local clock), to keep the timers running between refreshes. */
  receivedAt: number;
  busy: RentalAction | null;
  error: string | null;
  onAction(action: RentalAction): void;
  /** Opens the damage report for this rental. */
  onReportDamage(): void;
};

/** Bottom sheet for the rental in progress: what's happening, what it costs, what to do next. */
export function RentalPanel({ rental, receivedAt, busy, error, onAction, onReportDamage }: RentalPanelProps) {
  const theme = useTheme();
  const now = useNow();
  const live = liveRental(rental, receivedAt, now);
  const { car } = rental;
  const tripSeconds = live.drivingSeconds + live.parkingSeconds;

  const button = (action: RentalAction, title: string, variant: 'primary' | 'secondary' | 'ghost' = 'primary') => (
    <Button
      title={title}
      variant={variant}
      loading={busy === action}
      disabled={busy !== null && busy !== action}
      onPress={() => onAction(action)}
    />
  );

  return (
    <View style={[styles.card, { backgroundColor: theme.background, borderColor: theme.border }]}>
      <View style={styles.header}>
        <View style={{ flex: 1 }}>
          <ThemedText type="smallBold" themeColor="textSecondary">
            {STATUS_TITLES[rental.status]}
          </ThemedText>
          <ThemedText type="subtitle" numberOfLines={1}>{`${car.make} ${car.model}`}</ThemedText>
          <ThemedText type="small" themeColor="textSecondary">
            {`${car.color} · ${car.plateNumber} · ${car.isElectric ? 'battery' : 'fuel'} ${car.energyLevel}%`}
          </ThemedText>
        </View>
      </View>

      {rental.status === 'Reserved' && (
        <>
          <Big label="Free reservation left" value={formatDuration(live.freeSecondsLeft ?? 0)} />
          <ThemedText type="small" themeColor="textSecondary">
            Walk to the car. When you are next to it, unlock it and check it before driving.
          </ThemedText>
          {rental.payment.status === 'Held' && rental.payment.cardLabel && (
            <ThemedText type="small" themeColor="textSecondary">
              {`Deposit: ${formatSom(rental.payment.depositTyiyn)} held on ${rental.payment.cardLabel}.`}
            </ThemedText>
          )}
          {error && <Notice tone="danger" message={error} />}
          {button('inspect', 'Unlock and inspect')}
          {button('cancel', 'Cancel reservation', 'ghost')}
        </>
      )}

      {rental.status === 'Inspection' && (
        <>
          {live.freeSecondsLeft! > 0 ? (
            <Big label="Free inspection left" value={formatDuration(live.freeSecondsLeft!)} />
          ) : (
            <Big
              label={`Inspection · ${formatSom(rental.parkingRateTyiynPerMinute)}/min`}
              value={formatSom(live.priceTyiyn)}
            />
          )}
          <ThemedText type="small" themeColor="textSecondary">
            The doors are open. Walk around the car and look for damage or dirt. Report anything you find so
            you aren&apos;t blamed for it. If the car isn&apos;t fit to drive, cancel — the free inspection costs nothing.
          </ThemedText>
          {error && <Notice tone="danger" message={error} />}
          {button('drive', 'Start the trip')}
          <Button title="Report damage" variant="secondary" disabled={busy !== null} onPress={onReportDamage} />
          {button('cancel', 'Cancel — something is wrong', 'ghost')}
        </>
      )}

      {(rental.status === 'Driving' || rental.status === 'Parked') && (
        <>
          <View style={styles.stats}>
            <Big label="Trip time" value={formatDuration(tripSeconds)} />
            <Big label="So far" value={formatSom(live.priceTyiyn)} />
          </View>
          <ThemedText type="small" themeColor="textSecondary">
            {rental.status === 'Driving'
              ? `Driving · ${formatSom(rental.drivingRateTyiynPerMinute)}/min. Park to pause for ${formatSom(rental.parkingRateTyiynPerMinute)}/min.`
              : `Parked · ${formatSom(rental.parkingRateTyiynPerMinute)}/min. The car is locked and the engine is off.`}
          </ThemedText>
          {error && <Notice tone="danger" message={error} />}
          {rental.status === 'Driving' ? button('park', 'Park (pause)', 'secondary') : button('drive', 'Continue driving')}
          {button('finish', 'End trip', rental.status === 'Driving' ? 'primary' : 'secondary')}
          <Button title="Report damage or an accident" variant="ghost" disabled={busy !== null} onPress={onReportDamage} />
        </>
      )}
    </View>
  );
}

const STATUS_TITLES: Record<Rental['status'], string> = {
  Reserved: 'RESERVED',
  Inspection: 'INSPECTION',
  Driving: 'ON A TRIP',
  Parked: 'PARKED',
  Completed: 'FINISHED',
  Cancelled: 'CANCELLED',
};

function Big({ label, value }: { label: string; value: string }) {
  return (
    <View style={{ gap: Spacing.half }}>
      <ThemedText type="small" themeColor="textSecondary">
        {label}
      </ThemedText>
      <ThemedText style={styles.big}>{value}</ThemedText>
    </View>
  );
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
  stats: { flexDirection: 'row', gap: Spacing.five },
  big: { fontSize: 28, lineHeight: 34, fontWeight: 700, fontVariant: ['tabular-nums'] },
});
