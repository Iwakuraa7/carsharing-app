import { StyleSheet, View } from 'react-native';

import { signOut } from '@/api/auth';
import { useSession } from '@/auth/session';
import { FinesSection } from '@/components/fines-section';
import { PaymentSection } from '@/components/payment-section';
import { ThemedText } from '@/components/themed-text';
import { Button } from '@/components/ui/button';
import { Screen } from '@/components/ui/screen';
import { BottomTabInset, Spacing } from '@/constants/theme';
import { useTheme } from '@/hooks/use-theme';
import { formatPhone, isoToDisplayDate } from '@/utils/format';

export default function AccountScreen() {
  const user = useSession((s) => s.user)!;
  const theme = useTheme();

  return (
    <Screen title="Account">
      <View style={[styles.card, { backgroundColor: theme.backgroundElement }]}>
        <Row label="Name" value={user.fullName ?? '—'} />
        <Row label="Phone" value={formatPhone(user.phoneNumber)} />
        <Row label="Date of birth" value={isoToDisplayDate(user.dateOfBirth) || '—'} />
        <Row label="Status" value="Verified driver" />
      </View>
      <PaymentSection />
      <FinesSection />
      <View style={{ paddingBottom: BottomTabInset }}>
        <Button variant="secondary" title="Sign out" onPress={signOut} />
      </View>
    </Screen>
  );
}

function Row({ label, value }: { label: string; value: string }) {
  return (
    <View style={styles.row}>
      <ThemedText type="small" themeColor="textSecondary">
        {label}
      </ThemedText>
      <ThemedText>{value}</ThemedText>
    </View>
  );
}

const styles = StyleSheet.create({
  card: { borderRadius: Spacing.three, padding: Spacing.three, gap: Spacing.three },
  row: { gap: Spacing.half },
});
