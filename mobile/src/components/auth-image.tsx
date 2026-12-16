import { Image, type ImageStyle } from 'expo-image';
import type { StyleProp } from 'react-native';

import { API_URL } from '@/api/client';
import { useSession } from '@/auth/session';

type AuthImageProps = {
  /** API path, e.g. /api/damage/{id}/photos/{photoId}. */
  path: string;
  style?: StyleProp<ImageStyle>;
  accessibilityLabel?: string;
};

/** An image from our API, which needs the access token. On phones expo-image sends it as a header. */
export function AuthImage({ path, style, accessibilityLabel }: AuthImageProps) {
  const token = useSession((s) => s.accessToken);
  return (
    <Image
      source={{ uri: `${API_URL}${path}`, headers: token ? { Authorization: `Bearer ${token}` } : undefined }}
      style={style}
      contentFit="cover"
      transition={150}
      accessibilityLabel={accessibilityLabel}
    />
  );
}
