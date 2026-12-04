// Mirrors Admin.Implementation/Fees/DTOs/FeeDtos.cs and FeeDashboardService.cs.
// Amounts are minor units (1 ETB = 100); rates are basis points (1% = 100 bps).

export type FeePlanStatus = 'draft' | 'active' | 'suspended' | 'archived';
export type FeeVersionStatus = 'draft' | 'pending_approval' | 'scheduled' | 'active' | 'retired' | 'rejected';
export type FeeOverrideStatus = 'pending_approval' | 'active' | 'expired' | 'revoked' | 'rejected';
export type CalculationType = 'percentage' | 'fixed' | 'percentage_plus_fixed' | 'tiered';
export type TransactionType = 'payment' | 'refund' | 'payout';
export type FeeBearer = 'merchant' | 'customer' | 'split';

export interface FeePlanListItemDto {
  id: string;
  planCode: string;
  name: string;
  description: string | null;
  status: FeePlanStatus;
  supportedCurrencies: string[];
  latestVersionNumber: number | null;
  latestVersionStatus: FeeVersionStatus | null;
  activeVersionNumbers: number[];
  createdAtUtc: string;
  updatedAtUtc: string | null;
}

export interface FeePlanVersionSummaryDto {
  id: string;
  feePlanId: string;
  versionNumber: number;
  status: FeeVersionStatus;
  effectiveFromUtc: string | null;
  effectiveToUtc: string | null;
  changeSummary: string | null;
  ruleCount: number;
  createdBy: string;
  createdAtUtc: string;
  submittedBy: string | null;
  submittedAtUtc: string | null;
  approvedBy: string | null;
  approvedAtUtc: string | null;
  approvalRequestId: string | null;
  rowVersion: number;
}

export interface FeePlanDto {
  id: string;
  planCode: string;
  name: string;
  description: string | null;
  supportedCurrencies: string[];
  merchantCategories: string[];
  internalNotes: string | null;
  status: FeePlanStatus;
  createdBy: string;
  createdAtUtc: string;
  updatedAtUtc: string | null;
  versions: FeePlanVersionSummaryDto[];
}

export interface FeeRuleDto {
  id: string;
  name: string;
  transactionType: TransactionType;
  paymentMethod: string | null;
  providerCode: string | null;
  currency: string;
  calculationType: CalculationType;
  percentageBps: number | null;
  fixedAmountMinor: number | null;
  minFeeMinor: number | null;
  maxFeeMinor: number | null;
  tiers: string | null;
  feeBearer: FeeBearer;
  priority: number;
  effectiveFromUtc: string | null;
  effectiveToUtc: string | null;
  status: 'active' | 'inactive';
}

export interface FeePlanVersionDto {
  id: string;
  feePlanId: string;
  planCode: string;
  planName: string;
  versionNumber: number;
  basedOnVersionId: string | null;
  status: FeeVersionStatus;
  effectiveFromUtc: string | null;
  effectiveToUtc: string | null;
  changeSummary: string | null;
  createdBy: string;
  createdAtUtc: string;
  submittedBy: string | null;
  submittedAtUtc: string | null;
  approvedBy: string | null;
  approvedAtUtc: string | null;
  approvalRequestId: string | null;
  rowVersion: number;
  rules: FeeRuleDto[];
}

export interface FeeVersionHistoryItemDto {
  id: string;
  feePlanId: string;
  planCode: string;
  planName: string;
  versionNumber: number;
  status: FeeVersionStatus;
  effectiveFromUtc: string | null;
  effectiveToUtc: string | null;
  ruleCount: number;
  createdBy: string;
  createdAtUtc: string;
  approvedBy: string | null;
  approvedAtUtc: string | null;
  approvalRequestId: string | null;
}

export interface Paged<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}

export interface FeeRuleDiffDto {
  key: string;
  name: string;
  change: 'added' | 'removed' | 'changed' | 'unchanged';
  from: FeeRuleDto | null;
  to: FeeRuleDto | null;
  changedFields: string[];
}

export interface FeeVersionComparisonDto {
  fromVersionId: string;
  fromVersionNumber: number;
  toVersionId: string;
  toVersionNumber: number;
  rules: FeeRuleDiffDto[];
}

export interface MerchantFeeOverrideDto {
  id: string;
  merchantId: string;
  merchantName: string | null;
  feeRuleId: string;
  ruleName: string;
  planCode: string;
  versionNumber: number;
  originalPercentageBps: number | null;
  originalFixedAmountMinor: number | null;
  overridePercentageBps: number | null;
  overrideFixedAmountMinor: number | null;
  overrideMinFeeMinor: number | null;
  overrideMaxFeeMinor: number | null;
  reason: string;
  effectiveFromUtc: string;
  expiresAtUtc: string | null;
  status: FeeOverrideStatus;
  requestedBy: string;
  approvedBy: string | null;
  approvedAtUtc: string | null;
  approvalRequestId: string | null;
  createdAtUtc: string;
}

export interface ProviderFeeRuleDto {
  id: string;
  paymentMethod: string | null;
  transactionType: TransactionType;
  calculationType: CalculationType;
  percentageBps: number | null;
  fixedAmountMinor: number | null;
  minFeeMinor: number | null;
  maxFeeMinor: number | null;
}

export interface ProviderFeeScheduleDto {
  id: string;
  providerCode: string;
  name: string;
  currency: string;
  versionNumber: number;
  basedOnScheduleId: string | null;
  status: FeeVersionStatus;
  effectiveFromUtc: string | null;
  effectiveToUtc: string | null;
  notes: string | null;
  createdBy: string;
  createdAtUtc: string;
  submittedBy: string | null;
  submittedAtUtc: string | null;
  approvedBy: string | null;
  approvedAtUtc: string | null;
  approvalRequestId: string | null;
  rowVersion: number;
  rules: ProviderFeeRuleDto[];
}

export interface FeeAuditLogDto {
  id: string;
  occurredAtUtc: string;
  actorType: string;
  actorId: string | null;
  actorName: string | null;
  action: string;
  entityType: string | null;
  entityId: string | null;
  merchantId: string | null;
  outcome: string;
  reasonText: string | null;
  before: string | null;
  after: string | null;
  approvalId: string | null;
}

export interface FeeUpcomingItemDto {
  kind: 'fee_version' | 'provider_schedule';
  id: string;
  feePlanId: string | null;
  label: string;
  effectiveFromUtc: string | null;
  approvalRequestId: string | null;
}

export interface FeePendingApprovalDto {
  approvalId: string;
  actionType: string;
  targetEntityType: string;
  targetEntityId: string | null;
  reason: string;
  requestedBy: string;
  requestedAtUtc: string;
  expiresAtUtc: string;
}

export interface FeeExpiringOverrideDto {
  id: string;
  merchantId: string;
  merchantName: string | null;
  ruleName: string;
  expiresAtUtc: string | null;
}

export interface FeeDashboardDto {
  totalPlans: number;
  activePlans: number;
  plansByStatus: Record<string, number>;
  draftVersions: number;
  pendingVersions: number;
  scheduledVersions: number;
  pendingFeeApprovals: number;
  activeOverrides: number;
  activeProviderSchedules: number;
  upcoming: FeeUpcomingItemDto[];
  pendingApprovals: FeePendingApprovalDto[];
  expiringOverrides: FeeExpiringOverrideDto[];
  recentChanges: FeeAuditLogDto[];
}

// ── Requests ────────────────────────────────────────────────────────────────

export interface CreateFeePlanRequest {
  planCode: string;
  name: string;
  description: string | null;
  supportedCurrencies: string[];
  merchantCategories: string[];
  internalNotes: string | null;
}

export type UpdateFeePlanRequest = Omit<CreateFeePlanRequest, 'planCode'>;

export interface UpsertFeeRuleRequest {
  name: string;
  transactionType: TransactionType;
  paymentMethod: string | null;
  providerCode: string | null;
  currency: string;
  calculationType: CalculationType;
  percentageBps: number | null;
  fixedAmountMinor: number | null;
  minFeeMinor: number | null;
  maxFeeMinor: number | null;
  tiers: string | null;
  feeBearer: FeeBearer;
  priority: number;
  effectiveFromUtc: string | null;
  effectiveToUtc: string | null;
  status: 'active' | 'inactive';
}

export interface UpsertProviderFeeRuleRequest {
  paymentMethod: string | null;
  transactionType: TransactionType;
  calculationType: CalculationType;
  percentageBps: number | null;
  fixedAmountMinor: number | null;
  minFeeMinor: number | null;
  maxFeeMinor: number | null;
}

export interface SubmitFeeVersionRequest {
  reason: string;
  effectiveFromUtc: string | null;
  rowVersion: number;
}
