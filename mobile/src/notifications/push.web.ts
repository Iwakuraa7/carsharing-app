/**
 * Web version of ./push.ts: browsers get no Expo push notifications (the live connection still updates
 * the open page), and expo-notifications' native calls would throw here.
 */

export async function unregisterPush(): Promise<void> {}

export function usePushNotifications() {}
