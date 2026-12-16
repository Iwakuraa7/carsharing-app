import { Image, type ImageStyle } from 'expo-image';
import { useEffect, useState } from 'react';
import { View, type StyleProp } from 'react-native';

import { request } from '@/api/client';

type AuthImageProps = {
  path: string;
  style?: StyleProp<ImageStyle>;
  accessibilityLabel?: string;
};

/** On the web an <img> can't send headers, so the photo is downloaded with the token and shown from memory. */
export function AuthImage({ path, style, accessibilityLabel }: AuthImageProps) {
  const [url, setUrl] = useState<string | null>(null);

  useEffect(() => {
    let objectUrl: string | null = null;
    let cancelled = false;
    request(path)
      .then((response) => response.blob())
      .then((blob) => {
        if (cancelled) return;
        objectUrl = URL.createObjectURL(blob);
        setUrl(objectUrl);
      })
      .catch(() => {});
    return () => {
      cancelled = true;
      if (objectUrl) URL.revokeObjectURL(objectUrl);
    };
  }, [path]);

  if (!url) return <View style={[style as object, { backgroundColor: 'rgba(127,127,127,0.15)' }]} />;
  return <Image source={{ uri: url }} style={style} contentFit="cover" accessibilityLabel={accessibilityLabel} />;
}
