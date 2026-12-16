import { useQuery } from '@tanstack/react-query';
import { View } from 'react-native';

import { FINES_KEY, getMyFines } from '@/api/fines';
import { FineCard } from '@/components/fine-card';
import { ThemedText } from '@/components/themed-text';
import { Spacing } from '@/constants/theme';

/** Account → Fines: paid and cancelled fines (unpaid ones are in Payment, with a Pay button). Hidden when there are none. */
export function FinesSection() {
  const fines = useQuery({ queryKey: FINES_KEY, queryFn: getMyFines });
  const settled = fines.data?.filter((f) => f.status !== 'Unpaid') ?? [];
  if (settled.length === 0) return null;

  return (
    <View style={{ gap: Spacing.two }}>
      <ThemedText type="smallBold">Fines</ThemedText>
      {settled.map((fine) => (
        <FineCard key={fine.id} fine={fine} />
      ))}
    </View>
  );
}
