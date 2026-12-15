// Mirrors the backend DTOs (enums are serialized as strings).

export type UserRole = 'Customer' | 'Admin'
export type VerificationStatus = 'NotSubmitted' | 'Pending' | 'Approved' | 'Rejected'
export type DocumentType =
  | 'IdCardFront'
  | 'IdCardBack'
  | 'DriverLicenseFront'
  | 'DriverLicenseBack'
  | 'Selfie'

export interface User {
  id: string
  phoneNumber: string
  role: UserRole
  fullName: string | null
  dateOfBirth: string | null
  verificationStatus: VerificationStatus
  rejectionReason: string | null
  uploadedDocuments: DocumentType[]
  missingDocuments: DocumentType[]
}

export interface AuthResponse {
  accessToken: string
  accessTokenExpiresAt: string
  refreshToken: string
  refreshTokenExpiresAt: string
  user: User
}

export interface RequestOtpResponse {
  phoneNumber: string
  expiresAt: string
  resendAvailableAt: string
  devCode: string | null
}

export interface PagedResult<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
}

export interface AdminUserListItem {
  id: string
  phoneNumber: string
  fullName: string | null
  role: UserRole
  verificationStatus: VerificationStatus
  createdAt: string
  submittedAt: string | null
}

export interface AdminUserDetails {
  user: User
  age: number
  createdAt: string
  submittedAt: string | null
  reviewedAt: string | null
}

export interface ProblemDetails {
  title?: string
  detail?: string
  status?: number
  errors?: Record<string, string[]>
}

export const DOCUMENT_LABELS: Record<DocumentType, string> = {
  IdCardFront: 'ID card — front',
  IdCardBack: 'ID card — back',
  DriverLicenseFront: "Driver's licence — front",
  DriverLicenseBack: "Driver's licence — back",
  Selfie: 'Selfie with ID',
}

export const STATUS_LABELS: Record<VerificationStatus, string> = {
  NotSubmitted: 'Not submitted',
  Pending: 'Pending review',
  Approved: 'Approved',
  Rejected: 'Rejected',
}

export type CarStatus = 'Available' | 'Reserved' | 'InRental' | 'Service' | 'Offline'
export type CarClass = 'Economy' | 'Comfort' | 'Electric'
export type CarCommand = 'Unlock' | 'Lock' | 'EnableEngine' | 'DisableEngine'

export const CAR_STATUSES: CarStatus[] = ['Available', 'Reserved', 'InRental', 'Service', 'Offline']

export const CAR_STATUS_LABELS: Record<CarStatus, string> = {
  Available: 'Available',
  Reserved: 'Reserved',
  InRental: 'In rental',
  Service: 'Service',
  Offline: 'Offline',
}

export interface AdminCar {
  id: string
  plateNumber: string
  make: string
  model: string
  year: number
  color: string
  class: CarClass
  isElectric: boolean
  status: CarStatus
  telematicsId: string
  energyLevel: number
  estimatedRangeKm: number
  odometerKm: number
  isLocked: boolean
  isEngineEnabled: boolean
  latitude: number
  longitude: number
  lastSeenAt: string | null
  activeRental: ActiveRentalInfo | null
}

export interface Zone {
  id: string
  name: string
  type: 'Operating' | 'NoParking'
  /** [longitude, latitude] pairs, closed ring. */
  outline: [number, number][]
}

export type RentalStatus = 'Reserved' | 'Inspection' | 'Driving' | 'Parked' | 'Completed' | 'Cancelled'
export type RentalFilter = 'Active' | 'Completed' | 'Cancelled' | 'Unpaid' | 'All'
export type CancellationReason = 'ByCustomer' | 'ReservationExpired' | 'ByOperator'

export const RENTAL_STATUS_LABELS: Record<RentalStatus, string> = {
  Reserved: 'Reserved',
  Inspection: 'Inspection',
  Driving: 'Driving',
  Parked: 'Parked',
  Completed: 'Completed',
  Cancelled: 'Cancelled',
}

export const CANCELLATION_LABELS: Record<CancellationReason, string> = {
  ByCustomer: 'by customer',
  ReservationExpired: 'reservation expired',
  ByOperator: 'by operator',
}

export interface ActiveRentalInfo {
  id: string
  status: RentalStatus
  userPhone: string
  userName: string | null
}

export interface AdminRental {
  id: string
  status: RentalStatus
  userId: string
  userPhone: string
  userName: string | null
  carId: string
  carPlate: string
  carModel: string
  reservedAt: string
  inspectionStartedAt: string | null
  endedAt: string | null
  durationSeconds: number
  distanceKm: number | null
  priceTyiyn: number
  cancellationReason: CancellationReason | null
  payment: RentalPayment
}
// ---- Payments ----

export type PaymentStatus = 'None' | 'Held' | 'Pending' | 'Paid' | 'Unpaid' | 'NothingDue'

export const PAYMENT_STATUS_LABELS: Record<PaymentStatus, string> = {
  None: '—',
  Held: 'Deposit held',
  Pending: 'Charging…',
  Paid: 'Paid',
  Unpaid: 'Unpaid',
  NothingDue: 'Free',
}

export interface RentalPayment {
  status: PaymentStatus
  cardLabel: string | null
  depositTyiyn: number
  paidTyiyn: number
  refundedTyiyn: number
  amountDueTyiyn: number
}

export type PaymentKind = 'Hold' | 'Release' | 'Capture' | 'Charge' | 'Refund'

export const PAYMENT_KIND_LABELS: Record<PaymentKind, string> = {
  Hold: 'Deposit hold',
  Release: 'Deposit released',
  Capture: 'Paid from deposit',
  Charge: 'Card charge',
  Refund: 'Refund',
}

export interface AdminPayment {
  id: string
  createdAt: string
  kind: PaymentKind
  succeeded: boolean
  amountTyiyn: number
  userId: string
  userPhone: string
  userName: string | null
  rentalId: string | null
  cardLabel: string | null
  error: string | null
  note: string | null
}