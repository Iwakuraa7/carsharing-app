import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { ActivityIndicator, StyleSheet, View } from 'react-native';

import {
  addCard,
  BILLING_KEY,
  cardLabel,
  getBilling,
  payRental,
  removeCard,
  setDefaultCard,
  type PaymentCard,
  type UnpaidTrip,
} from '@/api/billing';
import { errorMessage } from '@/api/client';
import { FINES_KEY, payFine, type Fine } from '@/api/fines';
import { FineCard } from '@/components/fine-card';
import { ThemedText } from '@/components/themed-text';
import { Button } from '@/components/ui/button';
import { Notice } from '@/components/ui/notice';
import { TextField } from '@/components/ui/text-field';
import { Spacing } from '@/constants/theme';
import { useTheme } from '@/hooks/use-theme';
import { confirm } from '@/utils/confirm';
import { formatSom } from '@/utils/rental';

/** Account → Payment: unpaid trips and fines first (they block booking), then the cards. */
export function PaymentSection() {
  const theme = useTheme();
  const billing = useQuery({ queryKey: BILLING_KEY, queryFn: getBilling });
  const [adding, setAdding] = useState(false);

  if (billing.isPending) return <ActivityIndicator />;
  if (billing.isError) return <Notice tone="danger" message={errorMessage(billing.error)} />;

  const { cards, unpaidTrips, unpaidFines, depositTyiyn } = billing.data;

  return (
    <View style={styles.section}>
      <ThemedText type="smallBold">Payment</ThemedText>

      {unpaidTrips.map((trip) => (
        <UnpaidTripRow key={trip.rentalId} trip={trip} hasCard={cards.length > 0} />
      ))}

      {unpaidFines.map((fine) => (
        <UnpaidFineRow key={fine.id} fine={fine} hasCard={cards.length > 0} />
      ))}

      <View style={[styles.card, { backgroundColor: theme.backgroundElement }]}>
        {cards.length === 0 && !adding && (
          <ThemedText type="small" themeColor="textSecondary">
            {`Add a bank card to book cars. When you book, ${formatSom(depositTyiyn)} is held on the card ` +
              'and released after the trip; you pay only for the minutes you use.'}
          </ThemedText>
        )}
        {cards.map((card) => (
          <CardRow key={card.id} card={card} />
        ))}
        {adding ? (
          <AddCardForm onDone={() => setAdding(false)} />
        ) : (
          <Button title="Add a card" variant={cards.length ? 'secondary' : 'primary'} onPress={() => setAdding(true)} />
        )}
      </View>
    </View>
  );
}

function UnpaidTripRow({ trip, hasCard }: { trip: UnpaidTrip; hasCard: boolean }) {
  const queryClient = useQueryClient();
  const pay = useMutation({
    mutationFn: () => payRental(trip.rentalId),
    onSettled: () => queryClient.invalidateQueries({ queryKey: BILLING_KEY }),
  });

  return (
    <View style={{ gap: Spacing.two }}>
      <Notice
        tone="danger"
        title={`Unpaid trip: ${formatSom(trip.dueTyiyn)}`}
        message={
          `${trip.carModel} · ${new Date(trip.endedAt).toLocaleDateString()}. ` +
          'The bank refused the payment. Pay for it to book again.'
        }
      />
      {pay.isError && <Notice tone="danger" message={errorMessage(pay.error)} />}
      <Button
        title={hasCard ? `Pay ${formatSom(trip.dueTyiyn)} with the main card` : 'Add a card below to pay'}
        disabled={!hasCard}
        loading={pay.isPending}
        onPress={() => pay.mutate()}
      />
    </View>
  );
}

function UnpaidFineRow({ fine, hasCard }: { fine: Fine; hasCard: boolean }) {
  const queryClient = useQueryClient();
  const pay = useMutation({
    mutationFn: () => payFine(fine.id),
    onSettled: () => {
      queryClient.invalidateQueries({ queryKey: BILLING_KEY });
      queryClient.invalidateQueries({ queryKey: FINES_KEY });
    },
  });

  return (
    <FineCard fine={fine}>
      {pay.isError && <Notice tone="danger" message={errorMessage(pay.error)} />}
      <Button
        title={hasCard ? `Pay ${formatSom(fine.amountTyiyn)} with the main card` : 'Add a card below to pay'}
        disabled={!hasCard}
        loading={pay.isPending}
        onPress={() => pay.mutate()}
      />
    </FineCard>
  );
}

function CardRow({ card }: { card: PaymentCard }) {
  const theme = useTheme();
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: BILLING_KEY });
  const makeDefault = useMutation({ mutationFn: () => setDefaultCard(card.id), onSettled: refresh });
  const remove = useMutation({ mutationFn: () => removeCard(card.id), onSettled: refresh });
  const error = makeDefault.error ?? remove.error;

  async function onRemove() {
    if (await confirm('Remove the card?', cardLabel(card), 'Remove', true)) remove.mutate();
  }

  return (
    <View style={[styles.row, { borderBottomColor: theme.border }]}>
      <View style={styles.rowHeader}>
        <View style={{ flex: 1 }}>
          <ThemedText>{cardLabel(card)}</ThemedText>
          <ThemedText type="small" style={card.isExpired ? { color: theme.danger } : undefined} themeColor="textSecondary">
            {`${card.isExpired ? 'Expired' : 'Expires'} ${String(card.expMonth).padStart(2, '0')}/${String(card.expYear).slice(-2)}`}
          </ThemedText>
        </View>
        {card.isDefault && (
          <View style={[styles.badge, { backgroundColor: theme.tint }]}>
            <ThemedText type="smallBold" style={{ color: theme.onTint }}>
              Main
            </ThemedText>
          </View>
        )}
      </View>
      <View style={styles.actions}>
        {!card.isDefault && (
          <Button title="Make main" variant="ghost" loading={makeDefault.isPending} onPress={() => makeDefault.mutate()} />
        )}
        <Button title="Remove" variant="ghost" loading={remove.isPending} onPress={onRemove} />
      </View>
      {error && <Notice tone="danger" message={errorMessage(error)} />}
    </View>
  );
}

/** "4242424242424242" → "4242 4242 4242 4242" */
const groupDigits = (value: string) =>
  value.replace(/\D/g, '').slice(0, 19).replace(/(\d{4})(?=\d)/g, '$1 ');

/** "1229" → "12/29" */
const formatExpiry = (value: string) => {
  const digits = value.replace(/\D/g, '').slice(0, 4);
  return digits.length > 2 ? `${digits.slice(0, 2)}/${digits.slice(2)}` : digits;
};

function AddCardForm({ onDone }: { onDone(): void }) {
  const queryClient = useQueryClient();
  const [number, setNumber] = useState('');
  const [expiry, setExpiry] = useState('');
  const [cvc, setCvc] = useState('');

  const save = useMutation({
    mutationFn: () => {
      const [month, year] = expiry.split('/');
      return addCard({ number, expMonth: Number(month), expYear: 2000 + Number(year), cvc });
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: BILLING_KEY });
      onDone();
    },
  });

  const complete = number.replace(/\D/g, '').length >= 12 && /^\d{2}\/\d{2}$/.test(expiry) && /^\d{3,4}$/.test(cvc);

  return (
    <View style={{ gap: Spacing.three }}>
      <TextField
        label="Card number"
        value={number}
        onChangeText={(text) => setNumber(groupDigits(text))}
        placeholder="0000 0000 0000 0000"
        keyboardType="number-pad"
        autoComplete="cc-number"
        textContentType="creditCardNumber"
      />
      <View style={styles.pair}>
        <View style={{ flex: 1 }}>
          <TextField
            label="Expires"
            value={expiry}
            onChangeText={(text) => setExpiry(formatExpiry(text))}
            placeholder="MM/YY"
            keyboardType="number-pad"
            autoComplete="cc-exp"
          />
        </View>
        <View style={{ flex: 1 }}>
          <TextField
            label="CVC"
            value={cvc}
            onChangeText={(text) => setCvc(text.replace(/\D/g, '').slice(0, 4))}
            placeholder="123"
            keyboardType="number-pad"
            secureTextEntry
            autoComplete="cc-csc"
          />
        </View>
      </View>
      {__DEV__ && (
        <Notice
          title="Test cards (no real money)"
          message={
            '4242 4242 4242 4242 works · 4000 0000 0000 0002 is declined · ' +
            '4000 0000 0000 9995 has no money · 4000 0000 0000 0341 fails at the end of a trip. ' +
            'Any future date and any CVC.'
          }
        />
      )}
      {save.isError && <Notice tone="danger" message={errorMessage(save.error)} />}
      <Button title="Save card" disabled={!complete} loading={save.isPending} onPress={() => save.mutate()} />
      <Button title="Cancel" variant="ghost" onPress={onDone} disabled={save.isPending} />
    </View>
  );
}

const styles = StyleSheet.create({
  section: { gap: Spacing.three },
  card: { borderRadius: Spacing.three, padding: Spacing.three, gap: Spacing.three },
  row: { gap: Spacing.one, paddingBottom: Spacing.two, borderBottomWidth: StyleSheet.hairlineWidth },
  rowHeader: { flexDirection: 'row', alignItems: 'center', gap: Spacing.two },
  badge: { borderRadius: Spacing.two, paddingHorizontal: Spacing.two, paddingVertical: Spacing.half },
  actions: { flexDirection: 'row', justifyContent: 'flex-end', gap: Spacing.two },
  pair: { flexDirection: 'row', gap: Spacing.three },
});
