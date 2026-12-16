import Constants from 'expo-constants';
import * as Device from 'expo-device';
import * as Notifications from 'expo-notifications';
import { AndroidImportance } from 'expo-notifications';
import { router } from 'expo-router';
import { useEffect } from 'react';
import { Platform } from 'react-native';

import { api } from '@/api/client';
import { useSession } from '@/auth/session';

/**
 * Push notifications through Expo's push service. The backend sends them for things that happen while the
 * app may be closed: the free reservation running out, an operator ending the rental, a refused payment,
 * a refund, documents approved or rejected.
 *
 * Needs a real phone and an EAS project id (`npx eas init` adds it to app.json). Expo Go on Android can't
 * receive remote notifications any more, so use a development build there. Without these the app works
 * as before, minus the notifications.
 */

// The web uses push.web.ts instead.

// Show notifications even while the app is open (e.g. "3 min left" while looking at the map).
Notifications.setNotificationHandler({
  handleNotification: async () => ({
    shouldShowBanner: true,
    shouldShowList: true,
    shouldPlaySound: true,
    shouldSetBadge: false,
  }),
});

/** The token registered for this phone in this session, so sign-out can unregister it. */
let registeredToken: string | null = null;

async function registerForPush(): Promise<void> {
  if (!Device.isDevice) return; // simulators get no push token

  if (Platform.OS === 'android') {
    // Must match the channelId the backend sends (ExpoPushGateway).
    await Notifications.setNotificationChannelAsync('rentals', {
      name: 'Rentals and payments',
      importance: AndroidImportance.HIGH,
    });
  }

  let { status } = await Notifications.getPermissionsAsync();
  if (status !== 'granted') ({ status } = await Notifications.requestPermissionsAsync());
  if (status !== 'granted') return;

  const projectId = Constants.expoConfig?.extra?.eas?.projectId ?? Constants.easConfig?.projectId;
  if (!projectId) {
    console.warn('Push notifications are off: no EAS projectId in app.json (run `npx eas init`).');
    return;
  }

  const { data: token } = await Notifications.getExpoPushTokenAsync({ projectId });
  await api('/api/me/push-devices', { method: 'POST', body: { token, platform: Platform.OS } });
  registeredToken = token;
}

/** Stops notifications to this phone. Call before signing out, while the session still works. */
export async function unregisterPush(): Promise<void> {
  const token = registeredToken;
  if (!token) return;
  registeredToken = null;
  await api('/api/me/push-devices/remove', { method: 'POST', body: { token } }).catch(() => {});
}

/** Where a tapped notification takes the user, from the `kind` the backend puts in its data. */
function openFrom(response: Notifications.NotificationResponse) {
  const kind = response.notification.request.content.data?.kind;
  if (kind === 'payment_failed' || kind === 'refund' || kind === 'fine') router.navigate('/account');
  else if (typeof kind === 'string' && kind !== 'account_rejected') router.navigate('/');
  // account_* : the session update already shows the right screen.
}

/** Registers this phone once per signed-in user and opens the right screen when a notification is tapped. */
export function usePushNotifications() {
  const userId = useSession((s) => s.user?.id);
  const lastResponse = Notifications.useLastNotificationResponse();

  useEffect(() => {
    if (!userId) return;
    registerForPush().catch((error) => console.warn('Push registration failed:', error));
  }, [userId]);

  useEffect(() => {
    if (!lastResponse || !userId) return;
    openFrom(lastResponse);
    Notifications.clearLastNotificationResponse();
  }, [lastResponse, userId]);
}
