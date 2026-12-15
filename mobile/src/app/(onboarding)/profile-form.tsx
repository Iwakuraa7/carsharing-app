import { router } from 'expo-router';
import { useState } from 'react';

import { errorMessage } from '@/api/client';
import { updateProfile } from '@/api/me';
import { useSession } from '@/auth/session';
import { Button } from '@/components/ui/button';
import { Notice } from '@/components/ui/notice';
import { Screen } from '@/components/ui/screen';
import { TextField } from '@/components/ui/text-field';
import { isoToDisplayDate, maskDate, parseDate } from '@/utils/format';

export default function ProfileFormScreen() {
  const user = useSession((s) => s.user)!;
  const [fullName, setFullName] = useState(user.fullName ?? '');
  const [birthDate, setBirthDate] = useState(isoToDisplayDate(user.dateOfBirth));
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const isoDate = parseDate(birthDate);
  const dateError = birthDate.length === 10 && !isoDate ? 'This date does not exist.' : null;
  const canSave = fullName.trim().includes(' ') && isoDate !== null;

  async function handleSave() {
    if (!isoDate) return;
    setSaving(true);
    setError(null);
    try {
      await updateProfile(fullName.trim(), isoDate);
      router.back();
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setSaving(false);
    }
  }

  return (
    <Screen
      subtitle="Enter your details exactly as they appear on your ID card."
      footer={<Button title="Save" onPress={handleSave} loading={saving} disabled={!canSave} />}>
      <TextField
        label="Full name"
        value={fullName}
        onChangeText={setFullName}
        placeholder="Aibek Toktogulov"
        autoCapitalize="words"
        autoComplete="name"
        textContentType="name"
        returnKeyType="next"
      />
      <TextField
        label="Date of birth"
        value={birthDate}
        onChangeText={(text) => setBirthDate(maskDate(text))}
        placeholder="DD.MM.YYYY"
        keyboardType="number-pad"
        maxLength={10}
        error={dateError}
        hint="For example 20.05.1998"
      />
      {error && <Notice tone="danger" message={error} />}
    </Screen>
  );
}
