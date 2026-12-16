import { useSession } from '@/auth/session';

import { unregisterPush } from '@/notifications/push';

import { api } from './client';
import type { AuthResponse, RequestOtpResponse } from './types';

export function requestOtp(phoneNumber: string) {
  return api<RequestOtpResponse>('/api/auth/otp/request', {
    method: 'POST',
    body: { phoneNumber },
    auth: false,
  });
}

export async function verifyOtp(phoneNumber: string, code: string) {
  const auth = await api<AuthResponse>('/api/auth/otp/verify', {
    method: 'POST',
    body: { phoneNumber, code },
    auth: false,
  });
  await useSession.getState().setSession(auth);
  return auth;
}

/** Revokes the refresh token on the server (best effort) and forgets the session on this device. */
export async function signOut() {
  await unregisterPush(); // while the access token still works
  const { refreshToken, clear } = useSession.getState();
  if (refreshToken) {
    await api('/api/auth/logout', { method: 'POST', body: { refreshToken }, auth: false }).catch(() => {});
  }
  await clear();
}
