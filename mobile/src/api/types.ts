// Mirrors the backend DTOs (enums are serialized as strings).

export type UserRole = 'Customer' | 'Admin';
export type VerificationStatus = 'NotSubmitted' | 'Pending' | 'Approved' | 'Rejected';
export type DocumentType =
  | 'IdCardFront'
  | 'IdCardBack'
  | 'DriverLicenseFront'
  | 'DriverLicenseBack'
  | 'Selfie';

export interface User {
  id: string;
  phoneNumber: string;
  role: UserRole;
  fullName: string | null;
  /** ISO date, e.g. "1998-05-20" */
  dateOfBirth: string | null;
  verificationStatus: VerificationStatus;
  rejectionReason: string | null;
  uploadedDocuments: DocumentType[];
  missingDocuments: DocumentType[];
  /** An operator stopped this account from booking (a running trip can still be finished). */
  isBlocked: boolean;
  blockReason: string | null;
}

export interface AuthResponse {
  accessToken: string;
  accessTokenExpiresAt: string;
  refreshToken: string;
  refreshTokenExpiresAt: string;
  user: User;
}

export interface RequestOtpResponse {
  phoneNumber: string;
  expiresAt: string;
  resendAvailableAt: string;
  /** Only returned by a development backend. */
  devCode: string | null;
}

/** RFC 7807 error body returned by the backend. */
export interface ProblemDetails {
  title?: string;
  detail?: string;
  status?: number;
  errors?: Record<string, string[]>;
  retryAfterSeconds?: number;
  /** For 402 Payment Required: no_card, card_expired, card_declined or unpaid_trip. */
  code?: string;
}
