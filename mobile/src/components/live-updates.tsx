import { useLiveUpdates } from '@/api/live';
import { usePushNotifications } from '@/notifications/push';

/** Renders nothing: keeps the live connection and push registration running while signed in. */
export function LiveUpdates() {
  useLiveUpdates();
  usePushNotifications();
  return null;
}
