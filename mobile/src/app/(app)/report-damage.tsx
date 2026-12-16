import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Image } from 'expo-image';
import * as ImagePicker from 'expo-image-picker';
import { router, useLocalSearchParams } from 'expo-router';
import { useState } from 'react';
import { Alert, Platform, Pressable, StyleSheet, View } from 'react-native';

import { errorMessage } from '@/api/client';
import {
  DAMAGE_AREA_LABELS,
  DAMAGE_AREAS,
  damagePhotoPath,
  getKnownDamage,
  knownDamageKey,
  MAX_DAMAGE_PHOTOS,
  reportDamage,
  type DamageArea,
  type PickedPhoto,
} from '@/api/damage';
import { receiptKey } from '@/api/rentals';
import { AuthImage } from '@/components/auth-image';
import { ThemedText } from '@/components/themed-text';
import { Button } from '@/components/ui/button';
import { Notice } from '@/components/ui/notice';
import { Screen } from '@/components/ui/screen';
import { TextField } from '@/components/ui/text-field';
import { Spacing } from '@/constants/theme';
import { useTheme } from '@/hooks/use-theme';

// Readable and well under the 10 MB per photo limit.
const PHOTO_OPTIONS: ImagePicker.ImagePickerOptions = { mediaTypes: 'images', quality: 0.7 };

/**
 * Report damage or dirt with photos. During the inspection this proves it was there before the trip; during
 * a trip it reports an accident. Damage others already reported is shown first, so it isn't reported twice.
 */
export default function ReportDamageScreen() {
  const { rentalId, during } = useLocalSearchParams<{ rentalId: string; during?: 'inspection' | 'trip' }>();
  const theme = useTheme();
  const queryClient = useQueryClient();
  const [area, setArea] = useState<DamageArea | null>(null);
  const [description, setDescription] = useState('');
  const [photos, setPhotos] = useState<PickedPhoto[]>([]);
  const [pickError, setPickError] = useState<string | null>(null);

  const known = useQuery({ queryKey: knownDamageKey(rentalId), queryFn: () => getKnownDamage(rentalId) });

  const submit = useMutation({
    mutationFn: () => reportDamage(rentalId, area!, description.trim(), photos),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: knownDamageKey(rentalId) });
      queryClient.invalidateQueries({ queryKey: receiptKey(rentalId) });
      const message = during === 'trip'
        ? 'Support will look at it. If the car is not safe to drive, end the trip and call support.'
        : "It's on record that the damage was there before your trip.";
      if (Platform.OS === 'web') window.alert(`Thanks, report sent.\n\n${message}`);
      else Alert.alert('Thanks, report sent', message);
      router.back();
    },
  });

  async function pick(source: 'camera' | 'library') {
    setPickError(null);
    const left = MAX_DAMAGE_PHOTOS - photos.length;
    if (source === 'camera') {
      const permission = await ImagePicker.requestCameraPermissionsAsync();
      if (!permission.granted) {
        setPickError('Camera access is needed to photograph the damage. You can allow it in Settings.');
        return;
      }
    }
    const result =
      source === 'camera'
        ? await ImagePicker.launchCameraAsync(PHOTO_OPTIONS)
        : await ImagePicker.launchImageLibraryAsync({ ...PHOTO_OPTIONS, allowsMultipleSelection: true, selectionLimit: left });
    if (result.canceled) return;
    setPhotos((current) => [...current, ...result.assets].slice(0, MAX_DAMAGE_PHOTOS));
  }

  function addPhoto() {
    if (Platform.OS === 'web') {
      pick('library');
      return;
    }
    Alert.alert('Add photo', undefined, [
      { text: 'Take photo', onPress: () => pick('camera') },
      { text: 'Choose from gallery', onPress: () => pick('library') },
      { text: 'Cancel', style: 'cancel' },
    ]);
  }

  const ready = area !== null && description.trim().length > 0 && photos.length > 0;

  return (
    <Screen
      title={during === 'trip' ? 'Report damage or an accident' : 'Report damage'}
      subtitle="Photograph the damage close up and from a few steps away, so the car can be recognised."
      footer={
        <>
          {submit.isError && <Notice tone="danger" message={errorMessage(submit.error)} />}
          <Button title="Send report" loading={submit.isPending} disabled={!ready} onPress={() => submit.mutate()} />
          <Button title="Cancel" variant="ghost" disabled={submit.isPending} onPress={() => router.back()} />
        </>
      }>
      {known.data && known.data.length > 0 && (
        <View style={{ gap: Spacing.two }}>
          <ThemedText type="smallBold">Already reported on this car</ThemedText>
          <ThemedText type="small" themeColor="textSecondary">
            You don&apos;t need to report these again.
          </ThemedText>
          {known.data.map((d) => (
            <View key={d.id} style={[styles.known, { backgroundColor: theme.backgroundElement }]}>
              {d.photoIds[0] && (
                <AuthImage path={damagePhotoPath(d.id, d.photoIds[0])} style={styles.knownPhoto} accessibilityLabel="Damage photo" />
              )}
              <View style={{ flex: 1, gap: Spacing.half }}>
                <ThemedText type="smallBold">
                  {`${DAMAGE_AREA_LABELS[d.area]}${d.reportedByYou ? ' · by you' : ''}`}
                </ThemedText>
                <ThemedText type="small" numberOfLines={2}>{d.description}</ThemedText>
              </View>
            </View>
          ))}
        </View>
      )}

      <View style={{ gap: Spacing.two }}>
        <ThemedText type="smallBold">Where is it?</ThemedText>
        <View style={styles.chips}>
          {DAMAGE_AREAS.map((a) => {
            const selected = area === a.value;
            return (
              <Pressable
                key={a.value}
                accessibilityRole="radio"
                accessibilityState={{ selected }}
                onPress={() => setArea(a.value)}
                style={[styles.chip, { backgroundColor: selected ? theme.tint : theme.backgroundElement }]}>
                <ThemedText type="small" style={{ color: selected ? theme.onTint : theme.text }}>
                  {a.label}
                </ThemedText>
              </Pressable>
            );
          })}
        </View>
      </View>

      <TextField
        label="What's wrong?"
        placeholder="e.g. Deep scratch on the rear bumper, left side"
        value={description}
        onChangeText={setDescription}
        multiline
        maxLength={1000}
        style={{ minHeight: 88, textAlignVertical: 'top' }}
      />

      <View style={{ gap: Spacing.two }}>
        <ThemedText type="smallBold">{`Photos (${photos.length} of ${MAX_DAMAGE_PHOTOS})`}</ThemedText>
        <View style={styles.photos}>
          {photos.map((photo, i) => (
            <Pressable
              key={photo.uri}
              accessibilityLabel={`Remove photo ${i + 1}`}
              onPress={() => setPhotos((current) => current.filter((_, j) => j !== i))}>
              <Image source={{ uri: photo.uri }} style={styles.photo} contentFit="cover" />
              <View style={[styles.remove, { backgroundColor: theme.background }]}>
                <ThemedText type="smallBold">×</ThemedText>
              </View>
            </Pressable>
          ))}
          {photos.length < MAX_DAMAGE_PHOTOS && (
            <Pressable
              accessibilityRole="button"
              accessibilityLabel="Add photo"
              onPress={addPhoto}
              style={[styles.photo, styles.add, { borderColor: theme.border }]}>
              <ThemedText type="subtitle" themeColor="textSecondary">+</ThemedText>
            </Pressable>
          )}
        </View>
        {pickError && <Notice tone="danger" message={pickError} />}
      </View>
    </Screen>
  );
}

const styles = StyleSheet.create({
  chips: { flexDirection: 'row', flexWrap: 'wrap', gap: Spacing.two },
  chip: { paddingVertical: Spacing.two, paddingHorizontal: Spacing.three, borderRadius: 999 },
  photos: { flexDirection: 'row', flexWrap: 'wrap', gap: Spacing.two },
  photo: { width: 96, height: 96, borderRadius: Spacing.two },
  add: { borderWidth: 1, borderStyle: 'dashed', alignItems: 'center', justifyContent: 'center' },
  remove: {
    position: 'absolute', top: 4, right: 4, width: 24, height: 24, borderRadius: 12,
    alignItems: 'center', justifyContent: 'center',
  },
  known: { flexDirection: 'row', gap: Spacing.three, padding: Spacing.two, borderRadius: Spacing.three, alignItems: 'center' },
  knownPhoto: { width: 56, height: 56, borderRadius: Spacing.two },
});
