import { clearSession, getSession, setSession } from '../auth/session'
import { api, request } from './client'
import type {
  AdminCar,
  AdminDamage,
  AdminDamageDetail,
  AdminFine,
  AdminPayment,
  AdminRental,
  AdminRentalDetail,
  AdminUserDetails,
  AdminUserListItem,
  AuthResponse,
  CarCommand,
  CustomerDetails,
  CustomerFilter,
  CustomerListItem,
  CustomerSort,
  DamageStatus,
  DocumentType,
  FineStatus,
  IssueFine,
  PagedResult,
  RentalFilter,
  Report,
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
export const refundRental = (id: string, amountTyiyn: number, reason: string) =>
  api<AdminRental>(`/api/admin/rentals/${id}/refund`, { method: 'POST', body: { amountTyiyn, reason } })

export const retryRentalCharge = (id: string) => api<AdminRental>(`/api/admin/rentals/${id}/charge`, { method: 'POST' })

export function getPayments(options: { rentalId?: string; failedOnly?: boolean; page: number; pageSize: number }) {
  const query = new URLSearchParams({
    page: String(options.page),
    pageSize: String(options.pageSize),
    failedOnly: String(options.failedOnly ?? false),
  })
  if (options.rentalId) query.set('rentalId', options.rentalId)
  return api<PagedResult<AdminPayment>>(`/api/admin/payments?${query}`)
}

export const getRental = (id: string) => api<AdminRentalDetail>(`/api/admin/rentals/${id}`)

// ---- Customers ----

export function getCustomers(params: {
  search?: string
  filter: CustomerFilter
  sort: CustomerSort
  page: number
  pageSize: number
}) {
  const query = new URLSearchParams({
    filter: params.filter,
    sort: params.sort,
    page: String(params.page),
    pageSize: String(params.pageSize),
  })
  if (params.search) query.set('search', params.search)
  return api<PagedResult<CustomerListItem>>(`/api/admin/customers?${query}`)
}

export const getCustomer = (id: string) => api<CustomerDetails>(`/api/admin/customers/${id}`)

export const blockCustomer = (id: string, reason: string) =>
  api<CustomerDetails>(`/api/admin/customers/${id}/block`, { method: 'POST', body: { reason } })

export const unblockCustomer = (id: string) =>
  api<CustomerDetails>(`/api/admin/customers/${id}/unblock`, { method: 'POST' })

// ---- Reports ----

/** @param from first day, "YYYY-MM-DD" (Bishkek) @param to last day, inclusive */
export const getReport = (from: string, to: string) =>
  api<Report>(`/api/admin/reports?${new URLSearchParams({ from, to })}`)

/** Downloads the rentals CSV (it needs the auth header, so it can't be a plain link). */
export async function downloadRentalsCsv(from: string, to: string) {
  const response = await request(`/api/admin/reports/rentals.csv?${new URLSearchParams({ from, to })}`)
  const blob = await response.blob()
  const name = /filename="?([^";]+)"?/.exec(response.headers.get('Content-Disposition') ?? '')?.[1]
  const url = URL.createObjectURL(blob)
  const link = Object.assign(document.createElement('a'), { href: url, download: name ?? `rentals-${from}-${to}.csv` })
  link.click()
  URL.revokeObjectURL(url)
}

// ---- Fines ----

export function getFines(params: { status?: FineStatus; userId?: string; page: number; pageSize: number }) {
  const query = new URLSearchParams({ page: String(params.page), pageSize: String(params.pageSize) })
  if (params.status) query.set('status', params.status)
  if (params.userId) query.set('userId', params.userId)
  return api<PagedResult<AdminFine>>(`/api/admin/fines?${query}`)
}

export const issueFine = (fine: IssueFine) => api<AdminFine>('/api/admin/fines', { method: 'POST', body: fine })

export const chargeFine = (id: string) => api<AdminFine>(`/api/admin/fines/${id}/charge`, { method: 'POST' })

export const cancelFine = (id: string, reason: string) =>
  api<AdminFine>(`/api/admin/fines/${id}/cancel`, { method: 'POST', body: { reason } })

// ---- Damage ----

export function getDamageReports(params: { status?: DamageStatus; carId?: string; page: number; pageSize: number }) {
  const query = new URLSearchParams({ page: String(params.page), pageSize: String(params.pageSize) })
  if (params.status) query.set('status', params.status)
  if (params.carId) query.set('carId', params.carId)
  return api<PagedResult<AdminDamage>>(`/api/admin/damage?${query}`)
}

export const getDamageReport = (id: string) => api<AdminDamageDetail>(`/api/admin/damage/${id}`)

export const reviewDamage = (id: string, status: DamageStatus, note: string | null) =>
  api<AdminDamageDetail>(`/api/admin/damage/${id}/review`, { method: 'POST', body: { status, note } })

/** Damage photos need the auth header, so they're downloaded as blobs. */
export async function getDamagePhotoBlob(reportId: string, photoId: string) {
  const response = await request(`/api/damage/${reportId}/photos/${photoId}`)
  return response.blob()
}
