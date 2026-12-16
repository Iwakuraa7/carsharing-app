import { useQuery } from '@tanstack/react-query';
import { router, useLocalSearchParams } from 'expo-router';
import { ActivityIndicator, StyleSheet, View } from 'react-native';

import { errorMessage } from '@/api/client';
import { DAMAGE_AREA_LABELS, DAMAGE_STATUS_LABELS, damagePhotoPath } from '@/api/damage';
import { getReceipt, receiptKey, type PaymentKind, type RentalEvent, type TripReceipt } from '@/api/rentals';
import { AuthImage } from '@/components/auth-image';
import { FineCard } from '@/components/fine-card';
import { ThemedText } from '@/components/themed-text';
import { Button } from '@/components/ui/button';
import { Notice } from '@/components/ui/notice';
import { Screen } from '@/components/ui/screen';
import { Spacing } from '@/constants/theme';
import { useTheme } from '@/hooks/use-theme';
import { formatDuration, formatSom } from '@/utils/rental';

const time = new Intl.DateTimeFormat(undefined, { hour: '2-digit', minute: '2-digit' });
const dateTime = new Intl.DateTimeFormat(undefined, { day: 'numeric', month: 'long', hour: '2-digit', minute: '2-digit' });

const EVENT_LABELS: Record<RentalEvent['type'], string> = {
  Reserved: 'Booked',
  InspectionStarted: 'Unlocked, inspection',
  DrivingStarted: 'Trip started',
  Parked: 'Parked',
  DrivingResumed: 'Driving again',
  Completed: 'Trip finished',
  Cancelled: 'Cancelled',
};

const PAYMENT_LABELS: Record<PaymentKind, string> = {
  Hold: 'Deposit held',
  Release: 'Deposit released',
  Capture: 'Paid from the deposit',
  Charge: 'Charged to the card',
  Refund: 'Refunded',
};

/** The receipt of one trip: how the price adds up, what happened when, payments, damage and fines. */
export default function TripScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const receipt = useQuery({ queryKey: receiptKey(id), queryFn: () => getReceipt(id) });

  if (receipt.isPending) return <Screen><ActivityIndicator /></Screen>;
  if (receipt.isError) return <Screen><Notice tone="danger" message={errorMessage(receipt.error)} /></Screen>;

  return <Receipt receipt={receipt.data} />;
}

function Receipt({ receipt }: { receipt: TripReceipt }) {
  const theme = useTheme();
  const { rental, events, payments, damage, fines } = receipt;
  const { car, payment } = rental;
  const billableInspection = Math.max(0, rental.inspectionSeconds - rental.freeInspectionMinutes * 60);
  const perSecond = (seconds: number, rate: number) => Math.round((seconds * rate) / 60);

  return (
    <Screen
      title={`${car.make} ${car.model}`}
      subtitle={`${car.plateNumber} · ${dateTime.format(new Date(rental.reservedAt))}`}>
      {payment.status === 'Unpaid' && (
        <View style={{ gap: Spacing.two }}>
          <Notice
            tone="danger"
            title={`Unpaid: ${formatSom(payment.amountDueTyiyn)}`}
            message="The bank refused the payment for this trip. Pay it to book again."
          />
          <Button title="Pay in Account" variant="secondary" onPress={() => router.navigate('/account')} />
        </View>
      )}

      <Section title="Price">
        <Card>
          {rental.inspectionSeconds > 0 && (
            <Line
              label={`Inspection · ${formatDuration(rental.inspectionSeconds)}`}
              detail={billableInspection > 0 ? `over ${rental.freeInspectionMinutes} free min` : 'free'}
              value={formatSom(perSecond(billableInspection, rental.parkingRateTyiynPerMinute))}
            />
          )}
          {rental.drivingSeconds > 0 && (
            <Line
              label={`Driving · ${formatDuration(rental.drivingSeconds)}`}
              detail={`${formatSom(rental.drivingRateTyiynPerMinute)}/min`}
              value={formatSom(perSecond(rental.drivingSeconds, rental.drivingRateTyiynPerMinute))}
            />
          )}
          {rental.parkingSeconds > 0 && (
            <Line
              label={`Parked · ${formatDuration(rental.parkingSeconds)}`}
              detail={`${formatSom(rental.parkingRateTyiynPerMinute)}/min`}
              value={formatSom(perSecond(rental.parkingSeconds, rental.parkingRateTyiynPerMinute))}
            />
          )}
          <View style={[styles.total, { borderTopColor: theme.border }]}>
            <ThemedText type="smallBold">Total</ThemedText>
            <ThemedText type="smallBold" style={styles.num}>{formatSom(rental.priceTyiyn)}</ThemedText>
          </View>
          {payment.refundedTyiyn > 0 && (
            <Line label="Refunded" value={`−${formatSom(payment.refundedTyiyn)}`} valueColor={theme.success} />
          )}
          {rental.distanceKm !== null && <Line label="Distance" value={`${rental.distanceKm} km`} />}
        </Card>
        <ThemedText type="small" themeColor="textSecondary">
          Billed by the second. The total is what was charged; the lines are rounded.
        </ThemedText>
      </Section>

      <Section title="What happened">
        <Card>
          {events.map((event, i) => (
            <View key={i} style={styles.event}>
              <ThemedText type="small" themeColor="textSecondary" style={[styles.num, { width: 72 }]} numberOfLines={1}>
                {time.format(new Date(event.at))}
              </ThemedText>
              <View style={{ flex: 1 }}>
                <ThemedText type="small">{EVENT_LABELS[event.type]}</ThemedText>
                {event.actor !== 'Customer' && (
                  <ThemedText type="small" themeColor="textSecondary">
                    {event.actor === 'Operator' ? 'by support' : 'automatically'}
                  </ThemedText>
                )}
              </View>
              {event.odometerKm !== null && (
                <ThemedText type="small" themeColor="textSecondary" style={styles.num}>
                  {`${event.odometerKm.toLocaleString()} km`}
                </ThemedText>
              )}
            </View>
          ))}
        </Card>
      </Section>

      {payments.length > 0 && (
        <Section title="Payments">
          <Card>
            {payments.map((p, i) => (
              <Line
                key={i}
                label={`${PAYMENT_LABELS[p.kind]}${p.succeeded ? '' : ' — refused'}`}
                detail={[p.cardLabel, time.format(new Date(p.createdAt)), p.note].filter(Boolean).join(' · ')}
                value={`${p.kind === 'Refund' ? '−' : ''}${formatSom(p.amountTyiyn)}`}
                valueColor={!p.succeeded ? theme.danger : p.kind === 'Refund' ? theme.success : undefined}
                muted={p.kind === 'Hold' || p.kind === 'Release'}
              />
            ))}
          </Card>
          <ThemedText type="small" themeColor="textSecondary">
            The deposit is only blocked on the card while you drive; it is not a charge.
          </ThemedText>
        </Section>
      )}

      {damage.length > 0 && (
        <Section title="Damage you reported">
          {damage.map((d) => (
            <Card key={d.id}>
              <ThemedText type="smallBold">{`${DAMAGE_AREA_LABELS[d.area]} · ${DAMAGE_STATUS_LABELS[d.status]}`}</ThemedText>
              <ThemedText type="small">{d.description}</ThemedText>
              <View style={styles.photos}>
                {d.photoIds.map((photoId) => (
                  <AuthImage key={photoId} path={damagePhotoPath(d.id, photoId)} style={styles.photo} accessibilityLabel="Damage photo" />
                ))}
              </View>
              {d.reviewNote && (
                <ThemedText type="small" themeColor="textSecondary">{`Support: ${d.reviewNote}`}</ThemedText>
              )}
            </Card>
          ))}
        </Section>
      )}

      {fines.length > 0 && (
        <Section title="Fines">
          {fines.map((fine) => (
            <FineCard key={fine.id} fine={fine} />
          ))}
        </Section>
      )}
    </Screen>
  );
}

function Section({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <View style={{ gap: Spacing.two }}>
      <ThemedText type="smallBold">{title}</ThemedText>
      {children}
    </View>
  );
}

function Card({ children }: { children: React.ReactNode }) {
  const theme = useTheme();
  return <View style={[styles.card, { backgroundColor: theme.backgroundElement }]}>{children}</View>;
}

function Line(props: { label: string; detail?: string; value: string; valueColor?: string; muted?: boolean }) {
  return (
    <View style={styles.line}>
      <View style={{ flex: 1 }}>
        <ThemedText type="small" themeColor={props.muted ? 'textSecondary' : 'text'}>{props.label}</ThemedText>
        {props.detail ? (
          <ThemedText type="small" themeColor="textSecondary">{props.detail}</ThemedText>
        ) : null}
      </View>
      <ThemedText
        type="small"
        themeColor={props.muted ? 'textSecondary' : 'text'}
        style={[styles.num, props.valueColor ? { color: props.valueColor } : null]}>
        {props.value}
      </ThemedText>
    </View>
  );
}

const styles = StyleSheet.create({
  card: { borderRadius: Spacing.three, padding: Spacing.three, gap: Spacing.two },
  line: { flexDirection: 'row', alignItems: 'flex-start', justifyContent: 'space-between', gap: Spacing.three },
  total: { flexDirection: 'row', justifyContent: 'space-between', borderTopWidth: StyleSheet.hairlineWidth, paddingTop: Spacing.two },
  event: { flexDirection: 'row', alignItems: 'flex-start', gap: Spacing.two },
  num: { fontVariant: ['tabular-nums'] },
  photos: { flexDirection: 'row', flexWrap: 'wrap', gap: Spacing.two },
  photo: { width: 88, height: 88, borderRadius: Spacing.two },
});
