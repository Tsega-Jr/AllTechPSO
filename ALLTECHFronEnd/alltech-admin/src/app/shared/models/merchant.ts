// ── Merchant Domain Enums (matching backend C# enums via JsonStringEnumConverter) ──

export enum MerchantStatus {
  Draft = 'Draft',
  Submitted = 'Submitted',
  UnderReview = 'UnderReview',
  Remediation = 'Remediation',
  Approved = 'Approved',
  Active = 'Active',
  Restricted = 'Restricted',
  Suspended = 'Suspended',
  Rejected = 'Rejected',
  Closed = 'Closed'
}

export enum MerchantRiskTier {
  Low = 'Low',
  Standard = 'Standard',
  Elevated = 'Elevated',
  High = 'High'
}

export enum MerchantKybState {
  NotSubmitted = 'NotSubmitted',
  UnderReview = 'UnderReview',
  RemediationRequired = 'RemediationRequired',
  Verified = 'Verified'
}

export enum LegalEntityType {
  SoleProprietorship = 'SoleProprietorship',
  PrivateLimitedCompany = 'PrivateLimitedCompany',
  ShareCompany = 'ShareCompany',
  Partnership = 'Partnership',
  PublicEnterprise = 'PublicEnterprise',
  NonGovernmentalOrganization = 'NonGovernmentalOrganization',
  Other = 'Other'
}

export enum MerchantDocumentStatus {
  Pending = 'Pending',
  Verified = 'Verified',
  Rejected = 'Rejected',
  Expired = 'Expired'
}

export enum DocumentVerificationVerdict {
  Verified = 'Verified',
  Rejected = 'Rejected'
}

export enum MerchantUserStatus {
  Invited = 'Invited',
  Active = 'Active',
  Locked = 'Locked',
  Disabled = 'Disabled'
}

export enum SettlementAccountStatus {
  PendingVerification = 'PendingVerification',
  Verified = 'Verified',
  Rejected = 'Rejected',
  Suspended = 'Suspended'
}

export enum ComplianceReviewType {
  Kyb = 'Kyb',
  Periodic = 'Periodic',
  Triggered = 'Triggered',
  Aml = 'Aml',
  Sanctions = 'Sanctions'
}

export enum ComplianceReviewOutcome {
  Approve = 'Approve',
  Reject = 'Reject',
  Remediate = 'Remediate',
  Escalate = 'Escalate'
}

export enum MerchantApplicationStatus {
  Draft = 'Draft',
  Submitted = 'Submitted',
  UnderReview = 'UnderReview',
  Remediation = 'Remediation',
  Approved = 'Approved',
  Rejected = 'Rejected'
}

export enum MerchantApplicationType {
  New = 'New',
  Update = 'Update',
  Reactivation = 'Reactivation'
}

export enum MerchantHierarchyRelationship {
  SubMerchant = 'SubMerchant',
  Marketplace = 'Marketplace',
  Platform = 'Platform'
}

export enum OrganizationStatus {
  Active = 'Active',
  Suspended = 'Suspended',
  Closed = 'Closed'
}

export enum MerchantAdminAction {
  StartReview = 'start-review',
  Approve = 'approve',
  RequestInformation = 'request-information',
  Reject = 'reject',
  Suspend = 'suspend',
  Reinstate = 'reinstate',
  Restrict = 'restrict',
  Close = 'close'
}

// ── Type aliases matching previous union type names for backwards compatibility ──

export type MerchantStatusEnum = MerchantStatus;
export type MerchantRiskTierEnum = MerchantRiskTier;
export type MerchantKybStateEnum = MerchantKybState;
export type LegalEntityTypeEnum = LegalEntityType;
export type MerchantDocumentStatusEnum = MerchantDocumentStatus;
export type DocumentVerificationVerdictEnum = DocumentVerificationVerdict;
export type MerchantUserStatusEnum = MerchantUserStatus;
export type SettlementAccountStatusEnum = SettlementAccountStatus;
export type ComplianceReviewTypeEnum = ComplianceReviewType;
export type MerchantApplicationStatusEnum = MerchantApplicationStatus;
export type MerchantHierarchyRelationshipEnum = MerchantHierarchyRelationship;

// ── Merchant Models ─────────────────────────────────────────────────────────────

export interface Merchant {
  id: string;
  legalName: string;
  tradeName?: string | null;
  tin?: string | null;
  status: MerchantStatus;
}