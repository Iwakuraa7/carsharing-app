import { useQuery } from '@tanstack/react-query';
import { router } from 'expo-router';
import { useState } from 'react';
import { ActivityIndicator, Pressable, StyleSheet, View } from 'react-native';

import { signOut } from '@/api/auth';
import { errorMessage } from '@/api/client';
import { useLive } from '@/api/live';
import { getMe, submitVerification } from '@/api/me';
import { useSession } from '@/auth/session';
import { ThemedText } from '@/components/themed-text';
import { Button } from '@/components/ui/button';
import { Notice } from '@/components/ui/notice';
import { Screen } from '@/components/ui/screen';
import { Spacing } from '@/constants/theme';
import { useTheme } from '@/hooks/use-theme';
import { formatPhone } from '@/utils/format';

/**
 * Onboarding hub. Shows what's left to do before the user can rent a car,
 * and waits while an operator reviews the documents.
 */
export default function VerificationScreen() {
  const user = useSession((s) => s.user)!;
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const isPending = user.verificationStatus === 'Pending';

  // Refresh the user from the server. The operator's decision arrives over the live connection; without
  // it, check every 15 s while pending. getMe saves the user into the session, so approval moves the app
  // to the main screens by itself.
  const live = useLive((s) => s.connected);
  const me = useQuery({
    queryKey: ['me'],
    queryFn: getMe,
    refetchInterval: isPending ? (live ? 120_000 : 15_000) : false,
  });

  const profileDone = Boolean(user.fullName && user.dateOfBirth);
  const documentsDone = user.missingDocuments.length === 0;
  const totalDocuments = user.uploadedDocuments.length + user.missingDocuments.length;

  async function handleSubmit() {
    setSubmitting(true);
    setError(null);
    try {
      await submitVerification();
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setSubmitting(false);
    }
  }

  if (isPending) {
    return (
      <Screen
        title="Checking your documents"
        subtitle="An operator usually reviews new accounts within a few hours. We'll let you in as soon as you're approved."
        footer={<Button variant="ghost" title="Sign out" onPress={signOut} />}>
        <View style={styles.waiting}>
          <ActivityIndicator size="large" />
          <ThemedText type="small" themeColor="textSecondary">
            {me.isFetching ? 'Checking status…' : 'Status is checked automatically'}
          </ThemedText>
        </View>
        <Button variant="secondary" title="Check now" onPress={() => me.refetch()} loading={me.isFetching} />
      </Screen>
    );
  }

  return (
    <Screen
      title="Verify your account"
      subtitle={`Signed in as ${formatPhone(user.phoneNumber)}. Before your first trip we need to check that you can drive.`}
      footer={
        <>
          <Button
            title="Send for review"
            onPress={handleSubmit}
            loading={submitting}
            disabled={!profileDone || !documentsDone}
          />
          <Button variant="ghost" title="Sign out" onPress={signOut} />
        </>
      }>
      {user.verificationStatus === 'Rejected' && (
        <Notice
          tone="danger"
          title="Your documents were not accepted"
          message={user.rejectionReason ?? 'Please check your details and photos, then send them again.'}
        />
      )}

      <View style={styles.steps}>
        <Step
          number={1}
          title="Personal details"
          detail={profileDone ? user.fullName! : 'Full name and date of birth'}
          done={profileDone}
          onPress={() => router.push('/profile-form')}
        />
        <Step
          number={2}
          title="Document photos"
          detail={`${user.uploadedDocuments.length} of ${totalDocuments} uploaded`}
          done={documentsDone}
          onPress={() => router.push('/documents')}
        />
      </View>

      {error && <Notice tone="danger" message={error} />}
      {me.error && <Notice tone="danger" message={errorMessage(me.error)} />}

      <ThemedText type="small" themeColor="textSecondary">
        You must be at least 21 years old and hold a category B licence.
      </ThemedText>
    </Screen>
  );
}

function Step(props: { number: number; title: string; detail: string; done: boolean; onPress: () => void }) {
  const theme = useTheme();
  return (
    <Pressable
      accessibilityRole="button"
      onPress={props.onPress}
      style={({ pressed }) => [styles.step, { backgroundColor: theme.backgroundElement, opacity: pressed ? 0.7 : 1 }]}>
      <View style={[styles.badge, { backgroundColor: props.done ? theme.success : theme.backgroundSelected }]}>
        <ThemedText style={{ color: props.done ? theme.onTint : theme.text }}>
          {props.done ? '✓' : props.number}
        </ThemedText>
      </View>
      <View style={styles.stepText}>
        <ThemedText>{props.title}</ThemedText>
        <ThemedText type="small" themeColor="textSecondary">
          {props.detail}
        </ThemedText>
      </View>
      <ThemedText themeColor="textSecondary">›</ThemedText>
    </Pressable>
  );
}

const styles = StyleSheet.create({
  steps: { gap: Spacing.two },
  step: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: Spacing.three,
    padding: Spacing.three,
    borderRadius: Spacing.three,
  },
  badge: {
    width: 32,
    height: 32,
    borderRadius: 16,
    alignItems: 'center',
    justifyContent: 'center',
  },
  stepText: { flex: 1 },
  waiting: { alignItems: 'center', gap: Spacing.three, paddingVertical: Spacing.five },
});
