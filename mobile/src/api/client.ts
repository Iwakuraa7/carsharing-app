import { useSession } from '@/auth/session';

import type { AuthResponse, ProblemDetails } from './types';

/**
 * Base URL of the ASP.NET backend. On a physical phone "localhost" is the phone itself,
 * so set EXPO_PUBLIC_API_URL in .env to your PC's LAN IP, e.g. http://192.168.1.10:5080.
 */
export const API_URL = process.env.EXPO_PUBLIC_API_URL ?? 'http://localhost:5080';

export class ApiError extends Error {
  constructor(
    public status: number,
    public problem: ProblemDetails | undefined,
  ) {
    super(problemMessage(problem) ?? `Request failed (${status})`);
  }
}

/** A user-friendly message for any error thrown by `api()` or by fetch itself. */
export function errorMessage(error: unknown): string {
  if (error instanceof ApiError) return error.message;
  if (error instanceof TypeError) return "Can't reach the server. Check your internet connection.";
  return 'Something went wrong. Please try again.';
}

function problemMessage(problem: ProblemDetails | undefined): string | undefined {
  if (!problem) return undefined;
  const firstFieldError = problem.errors && Object.values(problem.errors)[0]?.[0];
  return firstFieldError ?? problem.detail ?? problem.title;
}

interface RequestOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'DELETE';
  /** Plain objects are sent as JSON; FormData is sent as multipart. */
  body?: unknown;
  /** Set to false for endpoints that don't need a signed-in user. */
  auth?: boolean;
}

export async function api<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const { auth = true } = options;

  let response = await send(path, options, auth ? useSession.getState().accessToken : null);

  // Access tokens live 30 minutes. On 401, get a new one with the refresh token and retry once.
  if (response.status === 401 && auth) {
    const newToken = await refreshAccessToken();
    if (newToken) response = await send(path, options, newToken);
  }

  return parse<T>(response);
}

/**
 * The raw response of an authenticated GET (for files such as photos), refreshing the token once on 401.
 * Throws an ApiError when the request fails.
 */
export async function request(path: string): Promise<Response> {
  let response = await send(path, {}, useSession.getState().accessToken);
  if (response.status === 401) {
    const newToken = await refreshAccessToken();
    if (newToken) response = await send(path, {}, newToken);
  }
  if (!response.ok) throw new ApiError(response.status, undefined);
  return response;
}

async function send(path: string, { method = 'GET', body }: RequestOptions, token: string | null) {
  const headers: Record<string, string> = { Accept: 'application/json' };
  if (token) headers.Authorization = `Bearer ${token}`;

  let payload: BodyInit | undefined;
  if (body instanceof FormData) {
    payload = body; // fetch sets the multipart boundary itself
  } else if (body !== undefined) {
    headers['Content-Type'] = 'application/json';
    payload = JSON.stringify(body);
  }

  return fetch(`${API_URL}${path}`, { method, headers, body: payload });
}

async function parse<T>(response: Response): Promise<T> {
  const text = await response.text();
  const data = text ? JSON.parse(text) : undefined;
  if (!response.ok) throw new ApiError(response.status, data as ProblemDetails | undefined);
  return data as T;
}

/** Seconds until a JWT expires (negative once expired), or null if it can't be read. */
function secondsLeft(token: string): number | null {
  try {
    const payload = token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/');
    const { exp } = JSON.parse(atob(payload)) as { exp?: number };
    return exp ? exp - Date.now() / 1000 : null;
  } catch {
    return null;
  }
}

/**
 * An access token that is good for at least another minute, refreshing it first if needed. For connections
 * that can't retry on 401 themselves, like the real-time hub.
 */
export async function freshAccessToken(): Promise<string | null> {
  const token = useSession.getState().accessToken;
  const left = token ? secondsLeft(token) : null;
  if (token && (left === null || left > 60)) return token;
  return refreshAccessToken();
}

// Several requests can hit 401 at the same time; they all wait for one shared refresh.
let refreshInFlight: Promise<string | null> | null = null;

function refreshAccessToken(): Promise<string | null> {
  refreshInFlight ??= doRefresh().finally(() => {
    refreshInFlight = null;
  });
  return refreshInFlight;
}

async function doRefresh(): Promise<string | null> {
  const session = useSession.getState();
  if (!session.refreshToken) return null;

  try {
    const response = await send('/api/auth/refresh', {
      method: 'POST',
      body: { refreshToken: session.refreshToken },
    }, null);

    if (response.status === 401) {
      // The session was revoked or expired: send the user back to sign-in.
      await session.clear();
      return null;
    }

    const auth = await parse<AuthResponse>(response);
    await session.setSession(auth);
    return auth.accessToken;
  } catch {
    return null; // offline: keep the session, the request will fail with its own error
  }
}
