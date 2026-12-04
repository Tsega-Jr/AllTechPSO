export interface ProviderVolumeDto {
  providerCode: string;
  volume: number;
  feeAmount: number;
  transactionCount: number;
  percentageShare: number;
}

export interface MerchantFinancialSummaryDto {
  merchantId: string;
  grossProcessedVolume: number;
  totalPlatformFees: number;
  netSettledAmount: number;
  totalRefundedAmount: number;
  availableBalance: number;
  totalTransactionsCount: number;
  successfulCount: number;
  failedCount: number;
  refundCount: number;
  currency: string;
  fromUtc: string;
  toUtc: string;
  providerBreakdown: ProviderVolumeDto[];
}

export interface MerchantLedgerBalanceDto {
  merchantId: string;
  totalCredits: number;
  totalDebits: number;
  availableBalance: number;
  currency: string;
  totalSettledTransactions: number;
}

export interface SettlementCalculationResultDto {
  merchantId: string;
  currency: string;
  cutoffTimeUtc: string;
  grossSettledVolume: number;
  platformFees: number;
  totalRefunds: number;
  totalPayoutsDisbursed: number;
  totalPayoutsPending: number;
  settleableBalance: number;
  currentLedgerBalance: number;
  settledTransactionCount: number;
  refundCount: number;
  payoutCount: number;
}

export interface LedgerEntrySummaryDto {
  id: string;
  accountId: string;
  accountType: string;
  transactionId?: string | null;
  amount: number;
  currency: string;
  entryType: string;
  description?: string | null;
  createdAtUtc: string;
}

