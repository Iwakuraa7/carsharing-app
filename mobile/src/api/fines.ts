import { api } from './client';

export type FineType = 'TrafficTicket' | 'Parking' | 'Cleaning' | 'Damage' | 'LostItem' | 'Other';
export type FineStatus = 'Unpaid' | 'Paid' | 'Cancelled';

export const FINE_TYPE_LABELS: Record<FineType, string> = {
  TrafficTicket: 'Traffic ticket',
  Parking: 'Parking violation',
  Cleaning: 'Cleaning',
  Damage: 'Damage',
  LostItem: 'Lost item',
  Other: 'Fine',
};

/** Money owed for breaking the rules during a trip. Charged to the card when issued. */
export interface Fine {
  id: string;
  type: FineType;
  amountTyiyn: number;
  description: string;
  status: FineStatus;
  issuedAt: string;
  paidAt: string | null;
  cancelledAt: string | null;
  cancelReason: string | null;
  rentalId: string | null;
  carPlate: string | null;
  carModel: string | null;
  tripStartedAt: string | null;
}

export const FINES_KEY = ['fines'] as const;

export const getMyFines = () => api<Fine[]>('/api/me/fines');

export const payFine = (fineId: string, cardId?: string) =>
  api<Fine>(`/api/me/fines/${fineId}/pay`, { method: 'POST', body: { cardId: cardId ?? null } });
