import { Stack } from 'expo-router';

export const unstable_settings = { initialRouteName: 'verification' };

export default function OnboardingLayout() {
  return (
    <Stack screenOptions={{ headerShadowVisible: false, headerBackButtonDisplayMode: 'minimal' }}>
      <Stack.Screen name="verification" options={{ headerShown: false }} />
      <Stack.Screen name="profile-form" options={{ title: 'Personal details' }} />
      <Stack.Screen name="documents" options={{ title: 'Documents' }} />
    </Stack>
  );
}
