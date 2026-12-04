export interface MerchantLedgerBalanceDto {
  merchantId: string;
  totalCredits: number;
  totalDebits: number;
  availableBalance: number;
  currency: string;
  totalSettledTransactions: number;
}

export interface LedgerEntrySummaryDto {
  id: string;
  accountId: string;
  accountType: string;
  transactionId: string | null;
  amount: number;
  currency: string;
  entryType: string;
  description: string | null;
  createdAtUtc: string;
}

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

export interface PaymentRefundDto {
  id: string;
  paymentIntentId: string;
  merchantId: string;
  amount: number;
  currency: string;
  status: string;
  reason: string | null;
  totalRefunded: number;
  remainingBalance: number;
  createdAtUtc: string;
}

export interface PaymentPayoutDto {
  id: string;
  merchantId: string;
  amount: number;
  currency: string;
  status: string;
  destinationType: string | null;
  destinationRef: string | null;
  bankFileReference: string | null;
  requiresComplianceHold: boolean;
  cutoffTime: string | null;
  failureReason: string | null;
  createdAtUtc: string;
  updatedAtUtc: string | null;
}

export interface PaymentRiskRuleDto {
  id: string;
  name: string;
  description: string | null;
  ruleType: string;
  status: string;
  priority: number;
  action: string;
  conditions: string;
  merchantId: string | null;
  createdAtUtc: string;
}

// ── Risk rules (owned by Payment; Admin proposes changes as approvals) ───────────────

export type RiskRuleType = 'amount_limit' | 'velocity' | 'blocklist';
export type RiskRuleAction = 'decline' | 'review';
export type RiskVelocitySubject = 'ip' | 'phone' | 'email' | 'merchant';
export type RiskBlocklistSubject = 'ip' | 'phone' | 'email';

export interface AmountLimitConditions { maxAmount: number; currency: string; }
export interface VelocityConditions { subject: RiskVelocitySubject; maxAttempts: number; windowSeconds: number; maxAmount?: number | null; }
export interface BlocklistConditions { subject: RiskBlocklistSubject; values: string[]; }
export type RiskRuleConditions = AmountLimitConditions | VelocityConditions | BlocklistConditions;

/** The rule body Admin sends to Payment's /internal/v1/risk/rules once approved. */
export interface RiskRuleDraft {
  name: string;
  description: string | null;
  ruleType: RiskRuleType;
  action: RiskRuleAction;
  priority: number;
  merchantId: string | null;
  conditions: RiskRuleConditions;
}

/** Admin's own view of whether risk rule changes can be requested yet. */
export interface RiskRuleCapabilitiesDto {
  paymentCommandsEnabled: boolean;
  ruleTypes: RiskRuleType[];
  actions: RiskRuleAction[];
}

/** Payment's admin/risk/alerts rows (sanctions screenings today). */
export interface AdminRiskAlertDto {
  id: string;
  source: string;
  subjectType: string;
  subjectId: string;
  result: string;
  detail: string | null;
  createdAtUtc: string;
  open: boolean;
}

export interface VelocityCounterDto {
  id: string;
  merchantId: string;
  counterKey: string;
  windowStart: string;
  windowSeconds: number;
  countValue: number;
  amountValue: number;
}

export interface ReconciliationStatementDto {
  id: string;
  providerCode: string;
  merchantId: string | null;
  currency: string;
  statementDate: string;
  periodStart: string;
  periodEnd: string;
  totalAmountClaimed: number;
  totalFeesClaimed: number;
  totalLineItems: number;
  status: string;
  sourceReference: string | null;
  matchedCount: number;
  unmatchedCount: number;
  disputedCount: number;
  createdAtUtc: string;
}

export interface ReconciliationItemDto {
  id: string;
  statementId: string;
  providerTransactionId: string;
  providerAmount: number;
  providerFee: number;
  currency: string;
  providerTransactionDate: string;
  matchStatus: string;
  matchedTransactionId: string | null;
  internalAmount: number | null;
  amountDiscrepancy: number | null;
  feeDiscrepancy: number | null;
  discrepancyReason: string | null;
  exceptionStatus: string | null;
  notes: string | null;
}

export interface AdminTransactionDto {
  id: string;
  merchantId: string;
  paymentIntentId: string | null;
  paymentAttemptId: string | null;
  customerId: string | null;
  customerReference: string | null;
  type: string;
  status: string;
  amount: number;
  currency: string;
  amountRefunded: number;
  feeAmount: number;
  provider: string | null;
  providerReference: string | null;
  failureCode: string | null;
  failureMessage: string | null;
  description: string | null;
  settledToLedger: boolean;
  createdAtUtc: string;
  authorizedAt: string | null;
  capturedAt: string | null;
}

export interface AdminTransactionPage {
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  items: AdminTransactionDto[];
}

export interface AdminPaymentAttemptDto {
  id: string;
  paymentIntentId: string;
  merchantId: string;
  providerCode: string | null;
  attemptNumber: number;
  status: string;
  amount: number;
  currency: string;
  providerReference: string | null;
  failureCode: string | null;
  failureMessage: string | null;
  startedAt: string;
  completedAt: string | null;
}

export interface AdminPaymentAttemptListDto extends AdminPaymentAttemptDto {
  transactionId: string | null;
  transactionType: string | null;
  transactionStatus: string | null;
  transactionReference: string | null;
  transactionAmount: number | null;
  transactionCurrency: string | null;
  transactionCreatedAtUtc: string | null;
}

export interface AdminPaymentAttemptPage {
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  items: AdminPaymentAttemptListDto[];
}

export interface AdminLedgerEntryDto {
  id: string;
  accountId: string;
  accountType: string | null;
  merchantId?: string | null;
  transactionId: string | null;
  amount: number;
  currency: string;
  entryType: string;
  description: string | null;
  postingDateUtc: string;
  reversalOfEntryId?: string | null;
}

export interface AdminTimelineEventDto {
  atUtc: string;
  event: string;
  status: string | null;
  detail: string | null;
  actor: string | null;
}

export interface AdminTransactionDetailDto {
  transaction: AdminTransactionDto;
  attempts: AdminPaymentAttemptDto[];
  ledgerEntries: AdminLedgerEntryDto[];
  timeline: AdminTimelineEventDto[];
}

export interface AdminRefundDto {
  id: string;
  originalTransactionId: string | null;
  paymentIntentId: string;
  merchantId: string;
  originalAmount: number;
  previouslyRefundedAmount: number;
  remainingRefundableAmount: number;
  requestedAmount: number;
  currency: string;
  status: string;
  reason: string | null;
  providerRefundReference: string | null;
  riskIndicator: string | null;
  approvalHistory: AdminTimelineEventDto[];
  createdAtUtc: string;
}

// ── Financial operations (Payment /api/v1/admin/{refunds,settlements,payouts}) ──
// Amounts are minor units (e.g. santim for ETB), matching Payment's AdminPaymentDtos.

export interface AdminFinancialSummaryDto {
  count: number;
  totalAmount: number;
  currency: string;
  byStatus: Record<string, number>;
}

export interface AdminPayoutDto {
  id: string;
  merchantId: string;
  amount: number;
  currency: string;
  status: string;
  destinationType: string | null;
  maskedBeneficiary: string | null;
  availableBalanceAtValidation: number | null;
  providerReference: string | null;
  providerResponse: string | null;
  requiresComplianceHold: boolean;
  holdReason: string | null;
  failureReason: string | null;
  approvalHistory: AdminTimelineEventDto[];
  createdAtUtc: string;
  updatedAtUtc: string | null;
}

export interface AdminPayoutAttemptDto {
  id: string;
  status: string;
  providerReference: string | null;
  detail: string | null;
  atUtc: string;
}

export interface AdminSettlementDto {
  id: string;
  merchantId: string;
  batchReference: string;
  periodStartUtc: string;
  periodEndUtc: string;
  grossAmount: number;
  refundDeductions: number;
  chargebacks: number;
  fees: number;
  reserves: number;
  adjustments: number;
  netAmount: number;
  includedTransactionCount: number;
  currency: string;
  status: string;
  reconciliationStatus: string | null;
  createdAtUtc: string;
}

export interface AdminSettlementItemDto {
  id: string;
  paymentAttemptId: string;
  amount: number;
  feeAmount: number;
  currency: string;
}

// ── Ledger, reconciliation, disputes and schedules (Payment /api/v1/admin/*) ──

export interface AdminLedgerAccountDto {
  id: string;
  merchantId: string | null;
  type: string;
  currency: string;
  name: string;
  debitTotal: number;
  creditTotal: number;
  balance: number;
}

export interface MerchantLedgerBalanceDto {
  merchantId: string;
  totalCredits: number;
  totalDebits: number;
  availableBalance: number;
  currency: string;
  totalSettledTransactions: number;
}

export interface AdminReconciliationRunDto {
  id: string;
  providerCode: string;
  merchantId: string | null;
  currency: string;
  statementDate: string;
  periodStart: string;
  periodEnd: string;
  expectedAmount: number;
  actualAmount: number;
  difference: number;
  totalLineItems: number;
  matchedCount: number;
  unmatchedCount: number;
  duplicateCount: number;
  missingCount: number;
  status: string;
  sourceReference: string | null;
  createdAtUtc: string;
}

export interface AdminReconciliationExceptionDto {
  id: string;
  statementId: string;
  providerTransactionId: string | null;
  providerAmount: number;
  internalAmount: number | null;
  amountDiscrepancy: number | null;
  matchStatus: string;
  exceptionStatus: string | null;
  discrepancyReason: string | null;
  notes: string | null;
  assignee: string | null;
  createdAtUtc: string;
}

export interface AdminDisputeDto {
  id: string;
  merchantId: string;
  paymentIntentId: string | null;
  caseType: string;
  status: string;
  description: string | null;
  createdAtUtc: string;
  deadlineUtc: string | null;
  resolvedAtUtc: string | null;
}

export interface AdminJobDto {
  id: string;
  name: string;
  kind: string;
  status: string;
  schedule: string | null;
  detail: string | null;
}

export interface AdminFinancialExceptionDto {
  id: string;
  kind: string;
  status: string;
  merchantId: string | null;
  relatedId: string | null;
  summary: string | null;
  assignee: string | null;
  createdAtUtc: string;
}
