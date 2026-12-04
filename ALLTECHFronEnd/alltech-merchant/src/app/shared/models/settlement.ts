export type { PagedResult } from './api-response';

export interface BatchTransactionItem {
  id: string;
  orderRef: string;
  method: string;
  amount: number;
  fee: number;
  net: number;
  date: string;
}

export interface SettlementBatchItem {
  batch: string;
  period: string;
  disbursedOn: string;
  transactionsCount: number;
  grossAmount: number;
  feeAmount: number;
  amount: number; // Net amount
  status: 'COMPLETED' | 'PROCESSING' | 'PENDING' | 'FAILED';
  destination: string;
  bankRef: string;
  transactions: BatchTransactionItem[];
}

export interface MerchantBalanceDto {
  available: number;
  pending: number;
  upcomingPayout: number;
  totalSettledMtd: number;
  currency: string;
  schedule: string;
  nextPayoutDate: string;
}

export interface SettlementFilter {
  search?: string;
  status?: string;
  dateFilter?: string;
  page?: number;
  pageSize?: number;
}
