import { StyleSheet, View } from 'react-native';

import { ThemedText } from '@/components/themed-text';
import { Spacing } from '@/constants/theme';
import { useTheme } from '@/hooks/use-theme';

type NoticeProps = {
  tone?: 'info' | 'danger' | 'success';
  title?: string;
  message: string;
};

/** A coloured box for errors, warnings and status messages. */
export function Notice({ tone = 'info', title, message }: NoticeProps) {
  const theme = useTheme();
  const accent = tone === 'danger' ? theme.danger : tone === 'success' ? theme.success : theme.tint;

  return (
    <View
      accessibilityRole={tone === 'danger' ? 'alert' : 'summary'}
      style={[styles.box, { backgroundColor: theme.backgroundElement, borderLeftColor: accent }]}>
      {title && <ThemedText type="smallBold">{title}</ThemedText>}
      <ThemedText type="small">{message}</ThemedText>
    </View>
  );
}

const styles = StyleSheet.create({
  box: {
    borderLeftWidth: 4,
    borderRadius: Spacing.two,
    padding: Spacing.three,
    gap: Spacing.one,
  },
});
