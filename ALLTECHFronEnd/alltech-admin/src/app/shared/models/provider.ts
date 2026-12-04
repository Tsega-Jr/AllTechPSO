// Provider integration contracts served by the Payment module (AdminProvidersController).
// Payment serializes enums as their names (global JsonStringEnumConverter).

export type ProviderType = 'MobileMoney' | 'Bank' | 'Card';

export type IntegrationStatus = 'Active' | 'Degraded' | 'Inactive' | 'Error' | 'Maintenance';

export type ProviderCapabilityType =
  | 'Payment'
  | 'PaymentStatusQuery'
  | 'Refund'
  | 'Webhook'
  | 'Payout'
  | 'BalanceQuery';

export type CredentialType =
  | 'ApiKey'
  | 'ClientId'
  | 'ClientSecret'
  | 'Username'
  | 'Password'
  | 'Certificate'
  | 'PrivateKey'
  | 'EncryptionKey'
  | 'Token';

/** GET admin/provider-integrations[/{id}]. Payment does not return baseUrl or metadata here. */
export interface ProviderIntegrationDto {
  id: string;
  providerCode: string;
  displayName: string;
  providerType: ProviderType;
  status: IntegrationStatus;
  isConfigured: boolean;
}

/** Returned by POST admin/providers/{id}/configuration and /availability. */
export interface AdminProviderIntegrationDto extends ProviderIntegrationDto {
  baseUrl: string | null;
  environmentHint: string | null;
}

/** GET admin/provider-credentials?providerIntegrationId=. Secrets are never returned. */
export interface ProviderCredentialDto {
  id: string;
  providerIntegrationId: string;
  credentialType: CredentialType;
  name: string;
  isActive: boolean;
  expiresAtUtc: string | null;
  lastRotatedAtUtc: string | null;
}

/** GET admin/provider-endpoints?providerIntegrationId= */
export interface ProviderEndpointDto {
  id: string;
  providerIntegrationId: string;
  name: string;
  url: string;
  httpMethod: string;
  purpose: string;
  isActive: boolean;
}

/** GET admin/provider-capabilities?providerIntegrationId= */
export interface ProviderCapabilityDto {
  id: string;
  providerIntegrationId: string;
  capability: ProviderCapabilityType;
  isEnabled: boolean;
}

/** GET admin/integration-health and GET admin/providers/{id}/health. Rates are fractions (0–1). */
export interface IntegrationHealthDto {
  integrationId: string;
  status: IntegrationStatus;
  responseTimeMs: number | null;
  successRate: number;
  failureRate: number;
  timeoutRate: number;
  lastCheckedAtUtc: string;
}

/** Body of POST admin/providers/{id}/configuration (Payment's AdminProviderConfigurationRequest). */
export interface ProviderConfigurationRequest {
  baseUrl: string | null;
  metadataJson: string | null;
  isConfigured: boolean | null;
  idempotencyKey: string | null;
  approvalReference: string | null;
}

/** Body Payment's /internal/v1/providers/{id}/availability receives once an approval executes. */
export interface ProviderAvailabilityRequest {
  status: IntegrationStatus;
  reason: string | null;
  idempotencyKey: string | null;
  approvalReference: string | null;
}
