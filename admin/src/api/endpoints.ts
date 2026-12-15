import { clearSession, getSession, setSession } from '../auth/session'
import { api, request } from './client'
import type {
  AdminCar,
  AdminRental,
  AdminUserDetails,
  AdminUserListItem,
  AuthResponse,
  CarCommand,
  DocumentType,
  PagedResult,
  RentalFilter,
  RequestOtpResponse,
  User,
  VerificationStatus,
  Zone,
} from './types'

export const requestOtp = (phoneNumber: string) =>
  api<RequestOtpResponse>('/api/auth/otp/request', { method: 'POST', body: { phoneNumber }, auth: false })

export async function verifyOtp(phoneNumber: string, code: string) {
  const auth = await api<AuthResponse>('/api/auth/otp/verify', {
    method: 'POST',
    body: { phoneNumber, code },
    auth: false,
  })
  setSession(auth)
  return auth
}

export async function signOut() {
  const refreshToken = getSession()?.refreshToken
  if (refreshToken) {
    await api('/api/auth/logout', { method: 'POST', body: { refreshToken }, auth: false }).catch(() => {})
  }
  clearSession()
}

export function getUsers(params: { status?: VerificationStatus; search?: string; page: number; pageSize: number }) {
  const query = new URLSearchParams({ page: String(params.page), pageSize: String(params.pageSize) })
  if (params.status) query.set('status', params.status)
  if (params.search) query.set('search', params.search)
  return api<PagedResult<AdminUserListItem>>(`/api/admin/users?${query}`)
}

export const getUser = (id: string) => api<AdminUserDetails>(`/api/admin/users/${id}`)

export const approveUser = (id: string) => api<User>(`/api/admin/users/${id}/approve`, { method: 'POST' })

export const rejectUser = (id: string, reason: string) =>
  api<User>(`/api/admin/users/${id}/reject`, { method: 'POST', body: { reason } })

/** Document photos need the auth header, so they're downloaded as blobs rather than linked directly. */
export async function getDocumentBlob(userId: string, type: DocumentType) {
  const response = await request(`/api/admin/users/${userId}/documents/${type}`)
  return response.blob()
}

export const getFleet = () => api<AdminCar[]>('/api/admin/cars')

export const getZones = () => api<Zone[]>('/api/zones')

export const setServiceMode = (id: string, inService: boolean) =>
  api<AdminCar>(`/api/admin/cars/${id}/service`, { method: 'PUT', body: { inService } })

export const sendCarCommand = (id: string, command: CarCommand) =>
  api<AdminCar>(`/api/admin/cars/${id}/commands/${command}`, { method: 'POST' })

export function getRentals(filter: RentalFilter, page: number, pageSize: number) {
  const query = new URLSearchParams({ filter, page: String(page), pageSize: String(pageSize) })
  return api<PagedResult<AdminRental>>(`/api/admin/rentals?${query}`)
}

export const endRental = (id: string) => api<AdminRental>(`/api/admin/rentals/${id}/end`, { method: 'POST' })