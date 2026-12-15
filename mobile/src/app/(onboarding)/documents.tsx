import * as ImagePicker from 'expo-image-picker';
import { useState } from 'react';
import { ActivityIndicator, Alert, Platform, Pressable, StyleSheet, View } from 'react-native';

import { errorMessage } from '@/api/client';
import { uploadDocument } from '@/api/me';
import type { DocumentType } from '@/api/types';
import { useSession } from '@/auth/session';
import { ThemedText } from '@/components/themed-text';
import { Notice } from '@/components/ui/notice';
import { Screen } from '@/components/ui/screen';
import { DOCUMENTS } from '@/constants/documents';
import { Spacing } from '@/constants/theme';
import { useTheme } from '@/hooks/use-theme';

// Phone photos are often 5-10 MB; 0.7 keeps them readable and well under the 10 MB limit.
const PHOTO_OPTIONS: ImagePicker.ImagePickerOptions = { mediaTypes: 'images', quality: 0.7 };

export default function DocumentsScreen() {
  const uploaded = useSession((s) => s.user?.uploadedDocuments ?? []);
  const [busyType, setBusyType] = useState<DocumentType | null>(null);
  const [error, setError] = useState<string | null>(null);

  async function pickAndUpload(type: DocumentType, source: 'camera' | 'library') {
    setError(null);

    if (source === 'camera') {
      const permission = await ImagePicker.requestCameraPermissionsAsync();
      if (!permission.granted) {
        setError('Camera access is needed to photograph your documents. You can allow it in Settings.');
        return;
      }
    }

    const result =
      source === 'camera'
        ? await ImagePicker.launchCameraAsync({
            ...PHOTO_OPTIONS,
            cameraType: type === 'Selfie' ? ImagePicker.CameraType.front : ImagePicker.CameraType.back,
          })
        : await ImagePicker.launchImageLibraryAsync(PHOTO_OPTIONS);

    if (result.canceled) return;

    setBusyType(type);
    try {
      await uploadDocument(type, result.assets[0]);
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusyType(null);
    }
  }

  function choose(type: DocumentType) {
    if (Platform.OS === 'web') {
      pickAndUpload(type, 'library');
      return;
    }
    Alert.alert('Add photo', undefined, [
      { text: 'Take photo', onPress: () => pickAndUpload(type, 'camera') },
      { text: 'Choose from gallery', onPress: () => pickAndUpload(type, 'library') },
      { text: 'Cancel', style: 'cancel' },
    ]);
  }

  return (
    <Screen subtitle="Take clear photos in good light. All text and corners should be visible, without glare.">
      <View style={styles.list}>
        {DOCUMENTS.map((doc) => (
          <DocumentRow
            key={doc.type}
            title={doc.title}
            hint={doc.hint}
            done={uploaded.includes(doc.type)}
            busy={busyType === doc.type}
            disabled={busyType !== null}
            onPress={() => choose(doc.type)}
          />
        ))}
      </View>
      {error && <Notice tone="danger" message={error} />}
      <ThemedText type="small" themeColor="textSecondary">
        Your photos are stored privately and are only seen by our verification team.
      </ThemedText>
    </Screen>
  );
}

function DocumentRow(props: {
  title: string;
  hint: string;
  done: boolean;
  busy: boolean;
  disabled: boolean;
  onPress: () => void;
}) {
  const theme = useTheme();
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={`${props.title}, ${props.done ? 'uploaded' : 'not uploaded'}`}
      disabled={props.disabled}
      onPress={props.onPress}
      style={({ pressed }) => [
        styles.row,
        { backgroundColor: theme.backgroundElement, opacity: pressed || (props.disabled && !props.busy) ? 0.6 : 1 },
      ]}>
      <View style={styles.rowText}>
        <ThemedText>{props.title}</ThemedText>
        <ThemedText type="small" themeColor="textSecondary">
          {props.hint}
        </ThemedText>
      </View>
      {props.busy ? (
        <ActivityIndicator />
      ) : (
        <ThemedText type="smallBold" style={{ color: props.done ? theme.success : theme.tint }}>
          {props.done ? '✓ Replace' : 'Add'}
        </ThemedText>
      )}
    </Pressable>
  );
}

const styles = StyleSheet.create({
  list: { gap: Spacing.two },
  row: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: Spacing.three,
    padding: Spacing.three,
    borderRadius: Spacing.three,
  },
  rowText: { flex: 1, gap: Spacing.half },
});
