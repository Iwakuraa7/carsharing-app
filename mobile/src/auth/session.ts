import { create } from 'zustand';

import type { AuthResponse, User } from '@/api/types';

import { deleteItem, getItem, setItem } from './token-storage';

const KEYS = {
  accessToken: 'session.accessToken',
  refreshToken: 'session.refreshToken',
  user: 'session.user',
} as const;

type Status = 'loading' | 'signedOut' | 'signedIn';

interface SessionState {
  status: Status;
  user: User | null;
  accessToken: string | null;
  refreshToken: string | null;

  /** Loads a saved session from secure storage when the app starts. */
  restore: () => Promise<void>;
  /** Saves tokens + user after sign-in or token refresh. */
  setSession: (auth: AuthResponse) => Promise<void>;
  /** Replaces the cached user (e.g. after a profile change). */
  setUser: (user: User) => Promise<void>;
  /** Forgets the session locally. Use `signOut` from `@/api/auth` to also revoke it on the server. */
  clear: () => Promise<void>;
}

export const useSession = create<SessionState>()((set) => ({
  status: 'loading',
  user: null,
  accessToken: null,
  refreshToken: null,

  restore: async () => {
    try {
      const [accessToken, refreshToken, userJson] = await Promise.all([
        getItem(KEYS.accessToken),
        getItem(KEYS.refreshToken),
        getItem(KEYS.user),
      ]);

      if (!refreshToken || !userJson) {
        set({ status: 'signedOut' });
        return;
      }

      // Start with the cached user so the app opens instantly (even offline);
      // screens refresh it from the server afterwards.
      set({ status: 'signedIn', accessToken, refreshToken, user: JSON.parse(userJson) as User });
    } catch {
      set({ status: 'signedOut' });
    }
  },

  setSession: async (auth) => {
    await Promise.all([
      setItem(KEYS.accessToken, auth.accessToken),
      setItem(KEYS.refreshToken, auth.refreshToken),
      setItem(KEYS.user, JSON.stringify(auth.user)),
    ]);
    set({
      status: 'signedIn',
      accessToken: auth.accessToken,
      refreshToken: auth.refreshToken,
      user: auth.user,
    });
  },

  setUser: async (user) => {
    await setItem(KEYS.user, JSON.stringify(user));
    set({ user });
  },

  clear: async () => {
    await Promise.all(Object.values(KEYS).map(deleteItem));
    set({ status: 'signedOut', user: null, accessToken: null, refreshToken: null });
  },
}));
