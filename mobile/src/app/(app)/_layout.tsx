import { Stack } from 'expo-router';

/** Main app for verified customers: the tabs, with trip receipts and damage reports opening on top. */
export default function AppLayout() {
  return (
    <Stack screenOptions={{ headerShown: false }}>
      <Stack.Screen name="(tabs)" />
      <Stack.Screen name="trip/[id]" options={{ headerShown: true, title: 'Trip', headerBackTitle: 'Trips' }} />
      <Stack.Screen name="report-damage" options={{ presentation: 'modal' }} />
    </Stack>
  );
}
