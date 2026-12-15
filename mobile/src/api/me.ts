import { Platform } from 'react-native';

import { useSession } from '@/auth/session';

import { api } from './client';
import type { DocumentType, User } from './types';

/** Every call returns the updated user, which is saved into the session right away. */
async function saveUser(request: Promise<User>) {
  const user = await request;
  await useSession.getState().setUser(user);
  return user;
}

export const getMe = () => saveUser(api<User>('/api/me'));

/** @param dateOfBirth ISO date "YYYY-MM-DD" */
export const updateProfile = (fullName: string, dateOfBirth: string) =>
  saveUser(api<User>('/api/me/profile', { method: 'PUT', body: { fullName, dateOfBirth } }));

export const submitVerification = () =>
  saveUser(api<User>('/api/me/verification', { method: 'POST' }));

export interface PickedPhoto {
  uri: string;
  mimeType?: string | null;
  fileName?: string | null;
}

export async function uploadDocument(type: DocumentType, photo: PickedPhoto) {
  const mimeType = photo.mimeType ?? 'image/jpeg';
  const fileName = photo.fileName ?? `${type}.${mimeType.split('/')[1] ?? 'jpg'}`;

  const form = new FormData();
  if (Platform.OS === 'web') {
    form.append('file', await (await fetch(photo.uri)).blob(), fileName);
  } else {
    // React Native's FormData accepts { uri, name, type } and streams the file from disk.
    form.append('file', { uri: photo.uri, name: fileName, type: mimeType } as unknown as Blob);
  }

  return saveUser(api<User>(`/api/me/documents/${type}`, { method: 'PUT', body: form }));
}
