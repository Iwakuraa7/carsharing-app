import type { ReactNode } from 'react';
import { StyleSheet, View } from 'react-native';

import { FINE_TYPE_LABELS, type Fine } from '@/api/fines';
import { ThemedText } from '@/components/themed-text';
import { Spacing } from '@/constants/theme';
import { useTheme } from '@/hooks/use-theme';
import { formatSom } from '@/utils/rental';

const date = new Intl.DateTimeFormat(undefined, { day: 'numeric', month: 'short', year: 'numeric' });

/** One fine: what for, how much, and whether it is paid. `children` go below (e.g. a Pay button). */
export function FineCard({ fine, children }: { fine: Fine; children?: ReactNode }) {
  const theme = useTheme();
  const status =
    fine.status === 'Paid'
      ? 'Paid'
      : fine.status === 'Cancelled'
        ? `Cancelled${fine.cancelReason ? `: ${fine.cancelReason}` : ''}`
        : 'Not paid yet — booking is paused until it is';
  const trip = fine.carModel && fine.tripStartedAt
    ? `${fine.carModel} · trip on ${date.format(new Date(fine.tripStartedAt))}`
    : `Issued ${date.format(new Date(fine.issuedAt))}`;

  return (
    <View style={[styles.card, { backgroundColor: theme.backgroundElement }]}>
      <View style={styles.line}>
        <ThemedText type="smallBold">{FINE_TYPE_LABELS[fine.type]}</ThemedText>
        <ThemedText
          type="smallBold"
          style={[styles.num, fine.status === 'Cancelled' && { textDecorationLine: 'line-through' }]}>
          {formatSom(fine.amountTyiyn)}
        </ThemedText>
      </View>
      <ThemedText type="small">{fine.description}</ThemedText>
      <ThemedText type="small" themeColor="textSecondary">{trip}</ThemedText>
      <ThemedText type="small" style={{ color: fine.status === 'Unpaid' ? theme.danger : theme.textSecondary }}>
        {status}
      </ThemedText>
      {children}
    </View>
  );
}

const styles = StyleSheet.create({
  card: { borderRadius: Spacing.three, padding: Spacing.three, gap: Spacing.two },
  line: { flexDirection: 'row', justifyContent: 'space-between', gap: Spacing.three },
  num: { fontVariant: ['tabular-nums'] },
});
