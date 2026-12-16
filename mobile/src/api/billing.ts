import { api } from './client';
import type { Fine } from './fines';
import type { Rental } from './rentals';

export interface PaymentCard {
  id: string;
  brand: string;
  last4: string;
  expMonth: number;
  expYear: number;
  isDefault: boolean;
  isExpired: boolean;
}

export interface UnpaidTrip {
  rentalId: string;
  endedAt: string;
  carModel: string;
  carPlate: string;
  totalTyiyn: number;
  dueTyiyn: number;
}

export interface Billing {
  cards: PaymentCard[];
  unpaidTrips: UnpaidTrip[];
  /** Everything owed: unpaid trips and unpaid fines. */
  amountDueTyiyn: number;
  /** Blocked on the card when booking, released after the trip. */
  depositTyiyn: number;
  /** Fines the bank refused when they were issued; they block booking like unpaid trips. */
  unpaidFines: Fine[];
}

export interface NewCard {
  number: string;
  expMonth: number;
  expYear: number;
  cvc: string;
}

export const BILLING_KEY = ['billing'] as const;

export const cardLabel = (card: Pick<PaymentCard, 'brand' | 'last4'>) => `${card.brand} •• ${card.last4}`;

export const getBilling = () => api<Billing>('/api/me/billing');

/** The number and CVC go to the payment provider through our API and are never stored. */
export const addCard = (card: NewCard) => api<PaymentCard>('/api/me/cards', { method: 'POST', body: card });

export const setDefaultCard = (id: string) => api<void>(`/api/me/cards/${id}/default`, { method: 'PUT' });

export const removeCard = (id: string) => api<void>(`/api/me/cards/${id}`, { method: 'DELETE' });

export const payRental = (rentalId: string, cardId?: string) =>
  api<Rental>(`/api/rentals/${rentalId}/pay`, { method: 'POST', body: { cardId: cardId ?? null } });
