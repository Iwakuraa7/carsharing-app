import { QueryClientProvider } from '@tanstack/react-query';
import { DarkTheme, DefaultTheme, Stack, ThemeProvider } from 'expo-router';
import * as SplashScreen from 'expo-splash-screen';
import { useEffect } from 'react';
import { useColorScheme } from 'react-native';

import { queryClient } from '@/api/query-client';
import { useSession } from '@/auth/session';
import { AnimatedSplashOverlay } from '@/components/animated-icon';
import { LiveUpdates } from '@/components/live-updates';

SplashScreen.preventAutoHideAsync();

/**
 * Three areas of the app, chosen by the session:
 *  - (auth)        signed out: phone number + SMS code
 *  - (onboarding)  signed in but not approved yet: profile, documents, waiting for review
 *  - (app)         approved customers: the real app
 * When the session changes, Expo Router's protected routes move the user automatically.
 */
export default function RootLayout() {
  const colorScheme = useColorScheme();
  const status = useSession((s) => s.status);
  const isApproved = useSession((s) => s.user?.verificationStatus === 'Approved');

  useEffect(() => {
    useSession.getState().restore();
  }, []);

  // Keep the native splash screen up until we know whether someone is signed in.
  if (status === 'loading') return null;

  const signedIn = status === 'signedIn';

  return (
    <QueryClientProvider client={queryClient}>
      {signedIn && <LiveUpdates />}
      <ThemeProvider value={colorScheme === 'dark' ? DarkTheme : DefaultTheme}>
        <Stack screenOptions={{ headerShown: false }}>
          <Stack.Protected guard={!signedIn}>
            <Stack.Screen name="(auth)" />
          </Stack.Protected>
          <Stack.Protected guard={signedIn && !isApproved}>
            <Stack.Screen name="(onboarding)" />
          </Stack.Protected>
          <Stack.Protected guard={signedIn && isApproved}>
            <Stack.Screen name="(app)" />
          </Stack.Protected>
        </Stack>
        <AnimatedSplashOverlay />
      </ThemeProvider>
    </QueryClientProvider>
  );
}
