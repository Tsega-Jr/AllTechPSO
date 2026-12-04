import {
  MerchantStatus,
  MerchantRiskTier,
  MerchantKybState,
  LegalEntityType,
  MerchantDocumentStatus,
  MerchantUserStatus,
  SettlementAccountStatus,
  ComplianceReviewType,
  MerchantApplicationStatus,
  MerchantHierarchyRelationship
} from './merchant';

export * from './merchant';

// ── Merchants (Merchant.Api MR-01–08 via Admin BFF) ─────────────────────────

export interface AdminMerchantListItemDto {
  id: string;
  name: string;
  legalName: string | null;
  tradingName: string | null;
  tin: string | null;
  supportPhone: string | null;
  supportEmail: string | null;
  status: MerchantStatus;
  riskTier: MerchantRiskTier;
  kybState: MerchantKybState;
  legalEntityType: LegalEntityType;
  registrationNumber: string | null;
  businessSector: string | null;
  createdAtUtc: string;
  updatedAtUtc: string | null;
}

export interface AdminMerchantHierarchyItemDto {
  id: string;
  name: string;
  status: MerchantStatus;
  relationship: MerchantHierarchyRelationship;
}

export interface AdminMerchantHierarchyDto {
  parentMerchantId: string | null;
  parentMerchantName: string | null;
  childMerchants: AdminMerchantHierarchyItemDto[];
}

export interface AdminMerchantProfileDto {
  id: string;
  name: string;
  legalName: string | null;
  tradingName: string | null;
  tin: string | null;
  status: MerchantStatus;
  riskTier: MerchantRiskTier;
  legalEntityType: LegalEntityType;
  registrationNumber: string | null;
  businessSector: string | null;
  physicalAddress: string | null;
  website: string | null;
  defaultCurrency: string;
  country: string;
  settlementCurrency: string;
  maskedSupportPhone: string | null;
  maskedSupportEmail: string | null;
  hierarchy: AdminMerchantHierarchyDto;
  createdAtUtc: string;
  activatedAtUtc: string | null;
  suspendedAtUtc: string | null;
  closedAtUtc: string | null;
}

export interface AdminMerchantBusinessInfoDto {
  legalName: string;
  tradingName: string | null;
  tin: string | null;
  registrationNumber: string | null;
  businessSector: string | null;
  physicalAddress: string | null;
  website: string | null;
  legalEntityType: LegalEntityType;
  status: MerchantStatus;
  riskTier: MerchantRiskTier;
}

export interface AdminBeneficialOwnerDto {
  id: string;
  fullName: string;
  ownershipPercentage: number | null;
  nationality: string | null;
  idType: string | null;
  dateOfBirth: string | null;
  isPep: boolean;
  pepCheckedAtUtc: string | null;
}

export interface AdminRepresentativeDto {
  userId: string;
  fullName: string;
  maskedEmail: string;
  maskedPhone: string;
  status: MerchantUserStatus;
}

export interface AdminMaskedSettlementAccountDto {
  id: string;
  bankName: string;
  maskedAccountNumber: string;
  accountHolderName: string;
  currency: string;
  status: SettlementAccountStatus;
  verifiedAtUtc: string | null;
}

export interface MerchantDocumentRequirementItemDto {
  documentType: string;
  name?: string;
  required?: boolean;
  status?: string;
}

export interface MerchantKybChecklistDto {
  merchantId: string;
  legalEntityType: string;
  verificationStatus: string;
  totalRequired: number;
  uploadedCount: number;
  verifiedCount: number;
  canSubmitForVerification: boolean;
  requirements: MerchantDocumentRequirementItemDto[];
}

export interface AdminReviewNoteDto {
  id: string;
  merchantId: string;
  reviewerUserId: string | null;
  reviewerEmail: string | null;
  reviewType: ComplianceReviewType;
  notes: string;
  createdAtUtc: string;
}

export interface AdminMerchantReviewDetailDto {
  merchantId: string;
  businessInfo: AdminMerchantBusinessInfoDto;
  beneficialOwners: AdminBeneficialOwnerDto[];
  representatives: AdminRepresentativeDto[];
  settlementAccount: AdminMaskedSettlementAccountDto | null;
  checklist: MerchantKybChecklistDto;
  notes: AdminReviewNoteDto[];
  currentStatus: MerchantStatus;
  currentApplicationStatus: MerchantApplicationStatus | null;
}

export interface AdminDocumentAccessLinkDto {
  url: string;
  expiresAtUtc: string;
  expiresInSeconds: number;
}

export interface AdminMerchantDocumentDto {
  id: string;
  merchantId: string;
  documentType: string;
  documentTitle: string;
  fileName: string | null;
  fileSizeBytes: number;
  mimeType: string | null;
  status: MerchantDocumentStatus;
  scanStatus: string;
  expiresAtUtc: string | null;
  uploadedAtUtc: string;
  reviewedAtUtc: string | null;
  rejectionReason: string | null;
  remark: string | null;
}

export interface AdminMerchantDecisionResultDto {
  merchantId: string;
  oldStatus: MerchantStatus;
  newStatus: MerchantStatus;
  reason: string | null;
  decidedAtUtc: string;
  reviewerEmail: string | null;
}

// ── Merchant operations (served by Merchant.Api) ────────────────────────────

export interface AdminMerchantOpsUserDto {
  id: string;
  merchantId: string;
  fullName: string;
  role: string;
  status: string;
  maskedEmail: string;
  maskedPhone: string;
}

export interface AdminMerchantRiskFlagDto {
  code: string;
  label: string;
  severity: string;
}

// ── Audit ─────────────────────────────────────────────────────────────────────

export interface AuditLogDto {
  id: number;
  actorId: string | null;
  actorName: string | null;
  actorType: string | null;
  action: string;
  resourceType: string | null;
  resourceId: string | null;
  before: string | null;
  after: string | null;
  ipAddress: string | null;
  userAgent: string | null;
  traceId: string | null;
  merchantId: string | null;
  occurredAtUtc: string;
}

/** Admin's own audit trail (approvals, fees) from GET admin/audit. Identity's log is AuditLogDto. */
export interface AdminAuditLogDto {
  id: string;
  eventId: string;
  occurredAtUtc: string;
  sourceModule: string;
  actorType: string;
  actorId: string | null;
  actorName: string | null;
  actorRoleSnapshot: string | null;
  action: string;
  entityType: string | null;
  entityId: string | null;
  merchantId: string | null;
  outcome: string;
  reasonText: string | null;
  before: string | null;
  after: string | null;
  ipAddress: string | null;
  correlationId: string | null;
  approvalId: string | null;
}

// ── Maintenance Windows ──────────────────────────────────────────────────────

export interface MaintenanceWindowDto {
  id: string;
  title: string;
  message: string;
  startsAtUtc: string;
  endsAtUtc: string;
  affectedServices: string[];
  severity: 'info' | 'warning' | 'critical';
  createdBy: string | null;
  createdAtUtc: string;
}

export interface CreateMaintenanceWindowRequest {
  title: string;
  message: string;
  startsAtUtc: string;
  endsAtUtc: string;
  affectedServices: string[];
  severity: 'info' | 'warning' | 'critical';
}

// ── System Settings ───────────────────────────────────────────────────────────

export interface SystemSettingDto {
  key: string;
  value: string;
  description: string | null;
  module: string;
  isSensitive: boolean;
  updatedAtUtc: string;
  updatedBy: string | null;
}

export interface MerchantIntegrationDto {
  id: string;
  merchantId: string;
  name: string;
  environment: string;
  status: string;
  paymentMethods: string | null;
}

export interface FeatureFlagDto {
  id: string;
  code: string;
  name: string;
  description: string | null;
  defaultEnabled: boolean;
  createdAtUtc: string;
}

export interface OperationalAlertDto {
  id: string;
  alertType: string;
  severity: string;
  source: string | null;
  message: string;
  payload: string | null;
  status: string;
  createdAtUtc: string;
  resolvedAtUtc: string | null;
}

export interface ConfigurationVersionDto {
  id: string;
  configKey: string;
  merchantId: string | null;
  version: number;
  value: string;
  status: string;
  approvedBy: string | null;
  approvedAtUtc: string | null;
  effectiveFromUtc: string | null;
  createdBy: string | null;
  createdAtUtc: string;
}

export interface DocumentCategoryOptionDto {
  value: string;
  label: string;
}

export interface DocumentTypeDto {
  id: string;
  name: string;
  module: string;
  documentCategory: string;
  allowedExtensions: string[];
  allowedMimeTypes: string[];
  maxFileSizeBytes: number;
  isActive: boolean;
  isRequired: boolean;
  description: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface MerchantSettingsDto {
  id: string;
  merchantId: string;
  maxPerTransaction: number;
  dailyLimit: number;
  allowedCurrencies: string[];
  enabledPaymentMethods: string[];
  feePlanCode: string;
  feePlanName: string | null;
  version: number;
  status: 'draft' | 'pending_approval' | 'active' | 'retired';
  effectiveFromUtc: string;
  effectiveToUtc: string | null;
  createdBy: string | null;
  approvedBy: string | null;
  approvedAtUtc: string | null;
  approvalRequestId: string | null;
  changeReason: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface SubmitMerchantSettingsRequest {
  maxPerTransaction: number;
  dailyLimit: number;
  allowedCurrencies: string[];
  enabledPaymentMethods: string[];
  feePlanCode: string;
  effectiveFromUtc?: string;
  reason?: string;
}

export interface PlatformCurrencyOptionDto {
  code: string;
  name: string;
  symbol: string;
  decimals: number;
  isDefault: boolean;
}

export interface PlatformPaymentMethodOptionDto {
  code: string;
  name: string;
  providerType: string;
  isActive: boolean;
}

export interface PlatformFeePlanOptionDto {
  code: string;
  name: string;
  description: string;
  feeType: string;
  defaultPercentageBps: number;
  fixedAmountEtb: number;
}

export interface PlatformPolicyLimitsDto {
  maxPerTransactionEtb: number;
  maxDailyLimitEtb: number;
  minTransactionEtb: number;
  requireDualApprovalForLimitIncreases: boolean;
}

export interface PlatformConfigurationOptionsDto {
  currencies: PlatformCurrencyOptionDto[];
  paymentMethods: PlatformPaymentMethodOptionDto[];
  feePlans: PlatformFeePlanOptionDto[];
  policyLimits: PlatformPolicyLimitsDto;
}

export interface MerchantDocumentRequirementDto {
  id: string;
  name: string;
  description: string;
  documentCategory: string;
  allowedExtensions: string[];
  allowedMimeTypes: string[];
  maxFileSizeBytes: number;
  isRequired: boolean;
  isActive: boolean;
}
