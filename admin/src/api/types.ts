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
  isBlocked: boolean
  blockReason: string | null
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
  /** Set for the charge or refund of a fine (those have no rental). */
  fineId: string | null
}
// ---- Rental detail ----

export type RentalEventType =
  | 'Reserved'
  | 'InspectionStarted'
  | 'DrivingStarted'
  | 'Parked'
  | 'DrivingResumed'
  | 'Completed'
  | 'Cancelled'
export type RentalActor = 'Customer' | 'Operator' | 'System'

export const RENTAL_EVENT_LABELS: Record<RentalEventType, string> = {
  Reserved: 'Booked',
  InspectionStarted: 'Unlocked for inspection',
  DrivingStarted: 'Trip started',
  Parked: 'Parked',
  DrivingResumed: 'Driving again',
  Completed: 'Trip finished',
  Cancelled: 'Cancelled',
}

export interface RentalEvent {
  type: RentalEventType
  actor: RentalActor
  at: string
  latitude: number | null
  longitude: number | null
  odometerKm: number | null
}

export interface AdminRentalDetail {
  rental: AdminRental
  carClass: CarClass
  reservationExpiresAt: string
  inspectionSeconds: number
  drivingSeconds: number
  parkingSeconds: number
  freeInspectionMinutes: number
  drivingRateTyiynPerMinute: number
  parkingRateTyiynPerMinute: number
  startOdometerKm: number | null
  endOdometerKm: number | null
  startLatitude: number | null
  startLongitude: number | null
  endLatitude: number | null
  endLongitude: number | null
  events: RentalEvent[]
  payments: AdminPayment[]
}

// ---- Customers ----

export type CustomerFilter = 'All' | 'Verified' | 'Pending' | 'WithDebt' | 'Blocked'
export type CustomerSort = 'Newest' | 'MostTrips' | 'MostSpent' | 'LastTrip'

export interface CustomerListItem {
  id: string
  phoneNumber: string
  fullName: string | null
  verificationStatus: VerificationStatus
  isBlocked: boolean
  createdAt: string
  trips: number
  spentTyiyn: number
  debtTyiyn: number
  lastTripAt: string | null
}

export interface CustomerStats {
  trips: number
  cancelledBookings: number
  spentTyiyn: number
  refundedTyiyn: number
  debtTyiyn: number
  drivingSeconds: number
  distanceKm: number
  firstTripAt: string | null
  lastTripAt: string | null
  finesPaidTyiyn: number
}

export interface CustomerCard {
  id: string
  label: string
  expMonth: number
  expYear: number
  isDefault: boolean
  createdAt: string
  removedAt: string | null
}

export interface CustomerDetails {
  id: string
  phoneNumber: string
  fullName: string | null
  verificationStatus: VerificationStatus
  createdAt: string
  isBlocked: boolean
  blockReason: string | null
  blockedAt: string | null
  phones: number
  stats: CustomerStats
  cards: CustomerCard[]
  rentals: AdminRental[]
  fines: AdminFine[]
}

// ---- Reports ----

export interface ReportTotals {
  trips: number
  cancelled: number
  revenueTyiyn: number
  refundsTyiyn: number
  avgTripSeconds: number
  avgTripPriceTyiyn: number
  distanceKm: number
  newCustomers: number
  activeCustomers: number
  utilizationPercent: number
  /** Fines collected (charged minus refunded). Not part of revenue, which is trips only. */
  finesTyiyn: number
}

export interface ReportDay {
  date: string
  trips: number
  cancelled: number
  revenueTyiyn: number
  newCustomers: number
}

export interface ReportClass {
  class: CarClass
  cars: number
  trips: number
  revenueTyiyn: number
  avgTripPriceTyiyn: number
}

export interface ReportCar {
  carId: string
  plateNumber: string
  model: string
  class: CarClass
  trips: number
  rentedSeconds: number
  revenueTyiyn: number
  utilizationPercent: number
}

export interface Report {
  from: string
  to: string
  totals: ReportTotals
  previous: ReportTotals
  outstandingDebtTyiyn: number
  days: ReportDay[]
  tripStartsByHour: number[]
  classes: ReportClass[]
  cars: ReportCar[]
}

// ---- Fines ----

export type FineType = 'TrafficTicket' | 'Parking' | 'Cleaning' | 'Damage' | 'LostItem' | 'Other'
export type FineStatus = 'Unpaid' | 'Paid' | 'Cancelled'

export const FINE_TYPES: { value: FineType; label: string }[] = [
  { value: 'TrafficTicket', label: 'Traffic ticket' },
  { value: 'Parking', label: 'Parking violation' },
  { value: 'Cleaning', label: 'Cleaning / smoking' },
  { value: 'Damage', label: 'Damage' },
  { value: 'LostItem', label: 'Lost item' },
  { value: 'Other', label: 'Other' },
]

export const FINE_TYPE_LABELS = Object.fromEntries(FINE_TYPES.map((t) => [t.value, t.label])) as Record<FineType, string>

export const FINE_STATUS_LABELS: Record<FineStatus, string> = {
  Unpaid: 'Unpaid',
  Paid: 'Paid',
  Cancelled: 'Cancelled',
}

export interface AdminFine {
  id: string
  userId: string
  userPhone: string
  userName: string | null
  rentalId: string | null
  carPlate: string | null
  carModel: string | null
  damageReportId: string | null
  type: FineType
  amountTyiyn: number
  description: string
  status: FineStatus
  issuedAt: string
  paidAt: string | null
  cancelledAt: string | null
  cancelReason: string | null
}

export interface IssueFine {
  userId: string
  type: FineType
  amountTyiyn: number
  description: string
  rentalId?: string | null
  damageReportId?: string | null
}

// ---- Damage ----

export type DamageArea = 'Front' | 'Rear' | 'LeftSide' | 'RightSide' | 'Roof' | 'Wheels' | 'Glass' | 'Interior' | 'Other'
export type DamageStatus = 'New' | 'Confirmed' | 'Dismissed' | 'Repaired'

export const DAMAGE_AREA_LABELS: Record<DamageArea, string> = {
  Front: 'Front',
  Rear: 'Rear',
  LeftSide: 'Left side',
  RightSide: 'Right side',
  Roof: 'Roof',
  Wheels: 'Wheels',
  Glass: 'Glass',
  Interior: 'Inside',
  Other: 'Other',
}

export const DAMAGE_STATUS_LABELS: Record<DamageStatus, string> = {
  New: 'New',
  Confirmed: 'Confirmed',
  Dismissed: 'Dismissed',
  Repaired: 'Repaired',
}

export interface AdminDamage {
  id: string
  carId: string
  carPlate: string
  carModel: string
  area: DamageArea
  description: string
  status: DamageStatus
  foundAtInspection: boolean
  reporterId: string
  reporterPhone: string
  reporterName: string | null
  rentalId: string | null
  createdAt: string
  photoCount: number
}

export interface AdminDamageDetail {
  report: AdminDamage
  photoIds: string[]
  reviewNote: string | null
  reviewedAt: string | null
  likelyResponsible: AdminRental | null
  otherOpenDamage: AdminDamage[]
  fines: AdminFine[]
}
