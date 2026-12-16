import { clearSession, getSession, setSession } from '../auth/session'
import type { AuthResponse, ProblemDetails } from './types'

// Requests go to the same origin; Vite proxies /api to the backend (see vite.config.ts).

export class ApiError extends Error {
  status: number
  problem?: ProblemDetails

  constructor(status: number, problem?: ProblemDetails) {
    const firstFieldError = problem?.errors && Object.values(problem.errors)[0]?.[0]
    super(firstFieldError ?? problem?.detail ?? problem?.title ?? `Request failed (${status})`)
    this.status = status
    this.problem = problem
  }
}

export function errorMessage(error: unknown): string {
  if (error instanceof ApiError) return error.message
  if (error instanceof TypeError) return "Can't reach the server. Is the backend running?"
  return 'Something went wrong.'
}

interface Options {
  method?: 'GET' | 'POST' | 'PUT' | 'DELETE'
  body?: unknown
  auth?: boolean
}

/** Fetch with the access token; on 401 refreshes the session once and retries. */
export async function request(path: string, { method = 'GET', body, auth = true }: Options = {}) {
  let response = await send(path, method, body, auth ? getSession()?.accessToken : undefined)

  if (response.status === 401 && auth) {
    const token = await refresh()
    if (token) response = await send(path, method, body, token)
  }

  if (!response.ok) {
    const text = await response.text()
    throw new ApiError(response.status, text ? (JSON.parse(text) as ProblemDetails) : undefined)
  }
  return response
}

export async function api<T>(path: string, options?: Options): Promise<T> {
  const response = await request(path, options)
  const text = await response.text()
  return (text ? JSON.parse(text) : undefined) as T
}

function send(path: string, method: string, body: unknown, token?: string) {
  const headers: Record<string, string> = { Accept: 'application/json' }
  if (token) headers.Authorization = `Bearer ${token}`
  if (body !== undefined) headers['Content-Type'] = 'application/json'
  return fetch(path, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) })
}

/** An access token good for at least another minute (refreshed first if needed), for the live connection. */
export async function freshAccessToken(): Promise<string | null> {
  const token = getSession()?.accessToken
  if (!token) return null
  try {
    const { exp } = JSON.parse(atob(token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/'))) as { exp?: number }
    if (!exp || exp - Date.now() / 1000 > 60) return token
  } catch {
    return token
  }
  return refresh()
}

let refreshing: Promise<string | null> | null = null

function refresh(): Promise<string | null> {
  refreshing ??= (async () => {
    const session = getSession()
    if (!session) return null
    try {
      const response = await send('/api/auth/refresh', 'POST', { refreshToken: session.refreshToken })
      if (!response.ok) {
        clearSession()
        return null
      }
      const auth = (await response.json()) as AuthResponse
      setSession(auth)
      return auth.accessToken
    } catch {
      return null
    }
  })().finally(() => {
    refreshing = null
  })
  return refreshing
}
