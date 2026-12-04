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

export type MerchantStatusName =
  | 'Draft'
  | 'Submitted'
  | 'UnderReview'
  | 'Remediation'
  | 'VerificationRequired'
  | 'Approved'
  | 'Active'
  | 'Restricted'
  | 'Suspended'
  | 'Rejected'
  | 'Blocked'
  | 'Closed'
  | 'Applied';

export enum OrganizationStatus {
  Active = 'Active',
  Suspended = 'Suspended',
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

export enum MerchantApplicationType {
  New = 'New',
  Update = 'Update',
  Reactivation = 'Reactivation'
}

export enum MerchantApplicationStatus {
  Draft = 'Draft',
  Submitted = 'Submitted',
  UnderReview = 'UnderReview',
  Remediation = 'Remediation',
  Approved = 'Approved',
  Rejected = 'Rejected'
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

export enum LegalEntityType {
  SoleProprietorship = 'SoleProprietorship',
  PrivateLimitedCompany = 'PrivateLimitedCompany',
  ShareCompany = 'ShareCompany',
  Partnership = 'Partnership',
  PublicEnterprise = 'PublicEnterprise',
  NonGovernmentalOrganization = 'NonGovernmentalOrganization',
  Other = 'Other'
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

export interface MerchantDto {
  id: string;
  legalName: string;
  tradeName: string | null;
  tin: string | null;
  status: MerchantStatus;
  supportPhone?: string | null;
  supportEmail?: string | null;
  organizationId?: string | null;
  organizationName?: string | null;
  joinedExistingOrganization?: boolean;
  legalEntityType?: LegalEntityType | null;
  registrationNumber?: string | null;
  businessSector?: string | null;
  physicalAddress?: string | null;
  website?: string | null;
}

export interface ApplyMerchantRequest {
  fullName: string;
  businessName: string;
  email: string | null;
  phone: string;
  tin: string | null;
  password: string;
  registerOrganization?: boolean;
  organizationName?: string | null;
  organizationLegalName?: string | null;
  organizationCountry?: string | null;
  legalName?: string | null;
  tradeName?: string | null;
  legalEntityType?: LegalEntityType;
  registrationNumber?: string | null;
  businessSector?: string | null;
  physicalAddress?: string | null;
  isDraft?: boolean;
  captchaToken?: string | null;
}

export interface BotProtectionConfigDto {
  enabled: boolean;
  provider: string;
  siteKey: string;
}

export interface UpdateMerchantApplicationRequest {
  legalName: string;
  tradeName?: string | null;
  legalEntityType: LegalEntityType;
  tin?: string | null;
  registrationNumber?: string | null;
  businessSector?: string | null;
  physicalAddress?: string | null;
  supportPhone?: string | null;
  supportEmail?: string | null;
  website?: string | null;
  submitForReview?: boolean;
}

export interface MerchantDocumentDto {
  id: string;
  merchantId: string;
  applicationId?: string | null;
  documentType: string;
  documentTitle: string;
  fileName: string | null;
  fileSizeBytes: number;
  mimeType: string | null;
  status: string;
  verifiedAtUtc?: string | null;
  expiresAtUtc?: string | null;
  remark?: string | null;
  createdAtUtc: string;
  downloadUrl?: string | null;
}

export interface MerchantDocumentRequirementItemDto {
  documentType: string;
  title: string;
  description: string;
  isMandatory: boolean;
  existingDocument?: MerchantDocumentDto | null;
  allowedExtensions?: string[];
  allowedMimeTypes?: string[];
  maxFileSizeBytes?: number;
}

export interface MerchantDocumentTypeInfoDto {
  code: string;
  name: string;
  description?: string | null;
  allowedExtensions?: string[];
  allowedMimeTypes?: string[];
  maxFileSizeBytes?: number;
  isRequired?: boolean;
}

export interface MerchantKybChecklistDto {
  merchantId: string;
  legalEntityType: LegalEntityType | string;
  verificationStatus: string;
  totalRequired: number;
  uploadedCount: number;
  verifiedCount: number;
  canSubmitForVerification: boolean;
  requirements: MerchantDocumentRequirementItemDto[];
  additionalDocuments: MerchantDocumentDto[];
}

export interface ProviderIntegrationDto {
  id: string;
  providerCode: string;
  displayName: string;
  providerType: number | string;
  status: 'Active' | 'Degraded' | 'Inactive' | 'Error' | 'Maintenance' | number;
  baseUrl?: string | null;
  isConfigured: boolean;
}

export interface SettlementAccountDto {
  id: string;
  merchantId: string;
  providerCode: string;
  providerName?: string | null;
  bankName?: string | null;
  accountNumber: string;
  accountHolderName: string;
  currency: string;
  status: SettlementAccountStatus;
  verificationHoldExpiresAtUtc?: string | null;
  verifiedAtUtc?: string | null;
  createdAtUtc: string;
  updatedAtUtc?: string | null;
}

export interface UpsertSettlementAccountRequest {
  providerCode: string;
  accountNumber: string;
  accountHolderName: string;
  bankName?: string;
}

export interface UpdateMerchantContactRequest {
  tradeName?: string | null;
  supportPhone?: string | null;
  supportEmail?: string | null;
  physicalAddress?: string | null;
  website?: string | null;
}

export interface MerchantAuditLogDto {
  id: string;
  merchantId: string;
  actorUserId?: string | null;
  actorEmail: string;
  actionType: string;
  fieldName: string;
  oldValue?: string | null;
  newValue?: string | null;
  ipAddress?: string | null;
  reason?: string | null;
  createdAtUtc: string;
}

export interface MerchantApiKeyDto {
  id: string;
  applicationId: string;
  environment: string;
  publicKey: string;
  secretKeyMasked: string;
  secretKey?: string | null;
  status: string;
  createdAtUtc: string;
  expiresAtUtc?: string | null;
}

export interface MerchantApiKeyItemDto {
  id: string;
  name: string;
  environment: 'Live' | 'Test';
  keyPrefix: string;
  secretKeyMasked: string;
  publicKey?: string | null;
  status: 'Active' | 'Expired' | 'Revoked' | 'Rotated';
  createdAtUtc: string;
  expiresAtUtc?: string | null;
  revokedAtUtc?: string | null;
  lastUsedAtUtc?: string | null;
  isInGracePeriod: boolean;
  remainingGraceHours?: number | null;
}


export interface MerchantWebhookEndpointDto {
  id: string;
  applicationId: string;
  url: string;
  environment: string;
  signingSecretMasked: string;
  signingSecret?: string | null;
  eventTypes: string[];
  status: string;
  description?: string | null;
  createdAtUtc: string;
}

export interface CreateMerchantWebhookRequest {
  url: string;
  eventTypes?: string[];
  description?: string | null;
  environment?: string | null;
}

export interface UpdateMerchantWebhookRequest {
  url: string;
  eventTypes?: string[];
  description?: string | null;
}

export interface ToggleWebhookEndpointStatusRequest {
  isActive: boolean;
}

export interface UpdateWebhookSubscriptionsRequest {
  eventTypes: string[];
}

export interface WebhookEventInfo {
  code: string;
  name: string;
  category: string;
  description: string;
  samplePayloadJson: string;
}

export interface WebhookTestPingResponse {
  success: boolean;
  statusCode?: number | null;
  message: string;
  elapsedMilliseconds: number;
}

export interface WebhookDeliveryAttemptDto {
  id: string;
  attemptNumber: number;
  isSuccess: boolean;
  responseStatusCode?: number | null;
  responseBodySummary?: string | null;
  durationMs?: number | null;
  attemptedAtUtc: string;
}

export interface MerchantWebhookDeliveryDto {
  id: string;
  webhookEndpointId: string;
  endpointUrl: string;
  eventType: string;
  status: string;
  attemptCount: number;
  lastStatusCode?: number | null;
  lastDurationMs?: number | null;
  payloadMasked?: string | null;
  responseSummary?: string | null;
  createdAtUtc: string;
  completedAtUtc?: string | null;
  attempts?: WebhookDeliveryAttemptDto[];
}

export interface EventNotificationPreferenceDto {
  eventKey: string;
  eventName: string;
  description: string;
  emailEnabled: boolean;
  smsEnabled: boolean;
}

export interface MerchantPreferencesDto {
  language: string;
  timezone: string;
  dateFormat: string;
  preferredCurrency: string;
  checkoutTimeout: string;
  autoRetryFailed: boolean;
  allowPartialRefunds: boolean;
  notificationEmail?: string | null;
  notificationPhone?: string | null;
  customerReceiptEmail: boolean;
  customerReceiptSms: boolean;
  eventChannels: EventNotificationPreferenceDto[];
  callbackUrl?: string | null;
  returnUrl?: string | null;
}

export interface PingTestResultDto {
  success: boolean;
  statusCode?: number | null;
  message: string;
  elapsedMilliseconds: number;
}

export interface TransactionInquiryResponseDto {
  transactionId: string;
  status: 'SUCCEEDED' | 'PENDING' | 'FAILED';
  isPaid: boolean;
  providerReference?: string;
  message: string;
  checkedAtUtc: string;
}



export type MerchantUserRole = 'Owner' | 'Finance' | 'Developer' | 'Support';

export interface MerchantUserDto {
  id: string;
  merchantId: string;
  userId: string | null;
  email: string;
  fullName: string | null;
  phone: string | null;
  role: MerchantUserRole | string;
  status: 'Active' | 'Invited' | 'Locked' | 'Disabled' | string;
  isHead?: boolean;
  lastLoginAtUtc: string | null;
  createdAtUtc: string;
  inviteLink?: string | null;
  permissions?: string[];
}

export interface InviteMerchantUserRequest {
  email: string;
  role: MerchantUserRole;
  fullName?: string | null;
}

export interface ChangeMerchantUserRoleRequest {
  role: MerchantUserRole;
}

export interface UserPermissionsDto {
  id: string;
  role: MerchantUserRole | string;
  encrypted?: string;
  encryptedPermissions?: string;
  permissions?: string[];
}

export interface ChangeMerchantUserPermissionsRequest {
  permissions?: string[];
  encryptedPermissions?: string;
}

export interface ValidateInvitationResponse {
  email: string;
  role: string;
  merchantName: string;
  fullName: string | null;
}

export interface AcceptMerchantInviteRequest {
  token: string;
  fullName: string;
  phone: string;
  password: string;
}

export interface SandboxResponsePayload {
  statusCode: string;
  body: string;
  headers?: Record<string, string>;
  elapsedMilliseconds?: number;
  outcome?: string;
}

export interface ResetSandboxResultDto {
  success: boolean;
  message: string;
  clearedTransactionsCount: number;
  resetAtUtc: string;
}

export interface SavedConsoleRequest {
  id: string;
  name: string;
  method: string;
  path: string;
  body: string;
  createdAt: string;
}



