import { Platform } from 'react-native';

import { api } from './client';

export type DamageArea = 'Front' | 'Rear' | 'LeftSide' | 'RightSide' | 'Roof' | 'Wheels' | 'Glass' | 'Interior' | 'Other';
export type DamageStatus = 'New' | 'Confirmed' | 'Dismissed' | 'Repaired';

export const DAMAGE_AREAS: { value: DamageArea; label: string }[] = [
  { value: 'Front', label: 'Front' },
  { value: 'Rear', label: 'Rear' },
  { value: 'LeftSide', label: 'Left side' },
  { value: 'RightSide', label: 'Right side' },
  { value: 'Roof', label: 'Roof' },
  { value: 'Wheels', label: 'Wheels' },
  { value: 'Glass', label: 'Glass' },
  { value: 'Interior', label: 'Inside' },
  { value: 'Other', label: 'Other' },
];

export const DAMAGE_AREA_LABELS = Object.fromEntries(DAMAGE_AREAS.map((a) => [a.value, a.label])) as Record<DamageArea, string>;

export const DAMAGE_STATUS_LABELS: Record<DamageStatus, string> = {
  New: 'Waiting for review',
  Confirmed: 'Confirmed',
  Dismissed: 'Dismissed',
  Repaired: 'Repaired',
};

export const MAX_DAMAGE_PHOTOS = 6;

/** A damage report the customer filed. */
export interface DamageReport {
  id: string;
  area: DamageArea;
  description: string;
  status: DamageStatus;
  foundAtInspection: boolean;
  createdAt: string;
  photoIds: string[];
  reviewNote: string | null;
}

/** Damage already reported on the car, shown during the inspection. */
export interface KnownDamage {
  id: string;
  area: DamageArea;
  description: string;
  status: DamageStatus;
  createdAt: string;
  photoIds: string[];
  reportedByYou: boolean;
}

export interface PickedPhoto {
  uri: string;
  mimeType?: string | null;
  fileName?: string | null;
}

export const knownDamageKey = (rentalId: string) => ['damage', rentalId] as const;

export const getKnownDamage = (rentalId: string) => api<KnownDamage[]>(`/api/rentals/${rentalId}/damage`);

/** Path of a damage photo; it needs the auth header, see AuthImage. */
export const damagePhotoPath = (reportId: string, photoId: string) => `/api/damage/${reportId}/photos/${photoId}`;

export async function reportDamage(rentalId: string, area: DamageArea, description: string, photos: PickedPhoto[]) {
  const form = new FormData();
  form.append('area', area);
  form.append('description', description);
  for (const [i, photo] of photos.entries()) {
    const mimeType = photo.mimeType ?? 'image/jpeg';
    const fileName = photo.fileName ?? `damage-${i + 1}.${mimeType.split('/')[1] ?? 'jpg'}`;
    if (Platform.OS === 'web') {
      form.append('photos', await (await fetch(photo.uri)).blob(), fileName);
    } else {
      // React Native's FormData accepts { uri, name, type } and streams the file from disk.
      form.append('photos', { uri: photo.uri, name: fileName, type: mimeType } as unknown as Blob);
    }
  }
  return api<DamageReport>(`/api/rentals/${rentalId}/damage`, { method: 'POST', body: form });
}
