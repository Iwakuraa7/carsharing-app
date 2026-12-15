import { router } from 'expo-router';
import { useState } from 'react';
import { StyleSheet, View } from 'react-native';

import { requestOtp } from '@/api/auth';
import { errorMessage } from '@/api/client';
import { ThemedText } from '@/components/themed-text';
import { Button } from '@/components/ui/button';
import { Notice } from '@/components/ui/notice';
import { Screen } from '@/components/ui/screen';
import { TextField } from '@/components/ui/text-field';
import { Spacing } from '@/constants/theme';
import { useTheme } from '@/hooks/use-theme';

/** Formats the 9 local digits as "555 123 456" while typing. */
function formatLocal(digits: string) {
  return [digits.slice(0, 3), digits.slice(3, 6), digits.slice(6, 9)].filter(Boolean).join(' ');
}

export default function SignInScreen() {
  const theme = useTheme();
  const [digits, setDigits] = useState('');
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const isComplete = digits.length === 9;

  async function handleContinue() {
    if (!isComplete) return;
    setLoading(true);
    setError(null);
    try {
      const response = await requestOtp(`+996${digits}`);
      router.push({
        pathname: '/verify',
        params: {
          phone: response.phoneNumber,
          resendAt: response.resendAvailableAt,
          devCode: response.devCode ?? '',
        },
      });
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setLoading(false);
    }
  }

  return (
    <Screen
      title="Sign in"
      subtitle="Enter your phone number. We'll send you a code by SMS."
      footer={<Button title="Get code" onPress={handleContinue} disabled={!isComplete} loading={loading} />}>
      <View style={styles.row}>
        <View style={[styles.prefix, { backgroundColor: theme.backgroundElement }]}>
          <ThemedText style={styles.prefixText}>+996</ThemedText>
        </View>
        <View style={styles.flex}>
          <TextField
            value={formatLocal(digits)}
            onChangeText={(text) => {
              // Accept pasted numbers like "0555 12 34 56" or "+996555123456" too.
              let next = text.replace(/\D/g, '');
              if (next.startsWith('996') && next.length > 9) next = next.slice(3);
              if (next.startsWith('0')) next = next.slice(1);
              setDigits(next.slice(0, 9));
              setError(null);
            }}
            placeholder="555 123 456"
            keyboardType="phone-pad"
            textContentType="telephoneNumber"
            autoComplete="tel"
            autoFocus
            returnKeyType="done"
            onSubmitEditing={handleContinue}
            accessibilityLabel="Phone number"
          />
        </View>
      </View>
      {error && <Notice tone="danger" message={error} />}
    </Screen>
  );
}

const styles = StyleSheet.create({
  row: { flexDirection: 'row', gap: Spacing.two, alignItems: 'flex-start' },
  prefix: {
    minHeight: 52,
    borderRadius: Spacing.three,
    paddingHorizontal: Spacing.three,
    justifyContent: 'center',
  },
  prefixText: { fontSize: 18 },
  flex: { flex: 1 },
});
