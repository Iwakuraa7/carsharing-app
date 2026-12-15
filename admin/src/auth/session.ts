import { useSyncExternalStore } from 'react'

import type { AuthResponse, User } from '../api/types'

/**
 * Admin session kept in localStorage so a page reload doesn't sign you out.
 * Good enough for a back-office tool on the operator's own computer.
 */
export interface Session {
  accessToken: string
  refreshToken: string
  user: User
}

const STORAGE_KEY = 'carsharing.admin.session'
const listeners = new Set<() => void>()

let current: Session | null = load()

function load(): Session | null {
  try {
    const raw = localStorage.getItem(STORAGE_KEY)
    return raw ? (JSON.parse(raw) as Session) : null
  } catch {
    return null
  }
}

function emit() {
  for (const listener of listeners) listener()
}

export function getSession() {
  return current
}

export function setSession(auth: AuthResponse) {
  current = { accessToken: auth.accessToken, refreshToken: auth.refreshToken, user: auth.user }
  localStorage.setItem(STORAGE_KEY, JSON.stringify(current))
  emit()
}

export function clearSession() {
  current = null
  localStorage.removeItem(STORAGE_KEY)
  emit()
}

export function useSession() {
  return useSyncExternalStore(
    (listener) => {
      listeners.add(listener)
      return () => listeners.delete(listener)
    },
    getSession,
  )
}
