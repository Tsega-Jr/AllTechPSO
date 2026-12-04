import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
import { ApiResponse } from '../../shared/models/api-response';
import { ApprovalDto, PagedApprovals } from '../../shared/models/approval';
import {
  AdminProviderIntegrationDto,
  IntegrationHealthDto,
  IntegrationStatus,
  ProviderAvailabilityRequest,
  ProviderCapabilityDto,
  ProviderConfigurationRequest,
  ProviderCredentialDto,
  ProviderEndpointDto,
  ProviderIntegrationDto
} from '../../shared/models/provider';
import { AVAILABILITY_ACTION, LIVE_CONFIG_ACTION } from './provider-format';

export interface ConfigurationChange {
  baseUrl: string | null;
  isConfigured: boolean | null;
}

/**
 * Provider data lives in the Payment module. Reads go to Payment's admin API through
 * the gateway; changes either call Payment directly (inactive providers) or raise an
 * Admin approval that Admin's outbox dispatches to Payment once approved.
 */
@Injectable({ providedIn: 'root' })
export class ProvidersService {
  private readonly api = inject(ApiService);

  list(): Observable<ApiResponse<ProviderIntegrationDto[]>> {
    return this.api.get<ProviderIntegrationDto[]>('admin/provider-integrations');
  }

  get(id: string): Observable<ApiResponse<ProviderIntegrationDto>> {
    return this.api.get<ProviderIntegrationDto>(`admin/provider-integrations/${id}`);
  }

  capabilities(id: string): Observable<ApiResponse<ProviderCapabilityDto[]>> {
    return this.api.get<ProviderCapabilityDto[]>('admin/provider-capabilities', { providerIntegrationId: id });
  }

  endpoints(id: string): Observable<ApiResponse<ProviderEndpointDto[]>> {
    return this.api.get<ProviderEndpointDto[]>('admin/provider-endpoints', { providerIntegrationId: id });
  }

  credentials(id: string): Observable<ApiResponse<ProviderCredentialDto[]>> {
    return this.api.get<ProviderCredentialDto[]>('admin/provider-credentials', { providerIntegrationId: id });
  }

  healthAll(): Observable<ApiResponse<IntegrationHealthDto[]>> {
    return this.api.get<IntegrationHealthDto[]>('admin/integration-health');
  }

  /** Runs a fresh health check; Payment records the result. */
  runHealthCheck(id: string): Observable<ApiResponse<IntegrationHealthDto>> {
    return this.api.get<IntegrationHealthDto>(`admin/providers/${id}/health`);
  }

  /** Direct save. Only used for inactive providers; live ones go through approval. */
  configure(id: string, change: ConfigurationChange): Observable<ApiResponse<AdminProviderIntegrationDto>> {
    const body: ProviderConfigurationRequest = {
      baseUrl: change.baseUrl,
      metadataJson: null,
      isConfigured: change.isConfigured,
      idempotencyKey: newKey(),
      approvalReference: null
    };
    return this.api.post<AdminProviderIntegrationDto>(`admin/providers/${id}/configuration`, body);
  }

  /** Approval requests raised for one provider, newest first. */
  approvalsFor(id: string): Observable<ApprovalDto[]> {
    return this.api.get<PagedApprovals>('admin/approvals', { targetEntityIds: id, pageSize: 50 }).pipe(
      map(r => [...(r.data?.items ?? [])]
        .filter(a => a.actionType.startsWith('provider.'))
        .sort((x, y) => y.requestedAtUtc.localeCompare(x.requestedAtUtc)))
    );
  }

  /** Pending provider approvals keyed by provider id, for the list badges. */
  pendingApprovals(ids: string[]): Observable<Record<string, ApprovalDto[]>> {
    return this.api.get<PagedApprovals>('admin/approvals', {
      targetEntityIds: [...new Set(ids)].slice(0, 100).join(','),
      status: 'pending',
      pageSize: 100
    }).pipe(map(r => {
      const byTarget: Record<string, ApprovalDto[]> = {};
      for (const a of r.data?.items ?? []) {
        if (!a.targetEntityId || !a.actionType.startsWith('provider.')) continue;
        (byTarget[a.targetEntityId] ??= []).push(a);
      }
      return byTarget;
    }));
  }

  /** The proposal is forwarded as-is to Payment's /internal/v1/providers/{id}/availability. */
  requestAvailability(p: ProviderIntegrationDto, target: IntegrationStatus, reason: string): Observable<ApiResponse<ApprovalDto>> {
    const proposal: ProviderAvailabilityRequest = {
      status: target,
      reason,
      idempotencyKey: null,
      approvalReference: null
    };
    return this.api.post<ApprovalDto>('admin/approvals', {
      actionType: AVAILABILITY_ACTION,
      targetModule: 'payment',
      targetEntityType: 'ProviderIntegration',
      targetEntityId: p.id,
      proposalJson: JSON.stringify(proposal),
      currentJson: JSON.stringify({ providerCode: p.providerCode, status: p.status }),
      reason,
      riskLevel: 'medium'
    });
  }

  /** The proposal is forwarded as-is to Payment's /internal/v1/providers/{id}/configuration. */
  requestLiveConfiguration(p: ProviderIntegrationDto, change: ConfigurationChange, reason: string): Observable<ApiResponse<ApprovalDto>> {
    const proposal: ProviderConfigurationRequest = {
      baseUrl: change.baseUrl,
      metadataJson: null,
      isConfigured: change.isConfigured,
      idempotencyKey: null,
      approvalReference: null
    };
    return this.api.post<ApprovalDto>('admin/approvals', {
      actionType: LIVE_CONFIG_ACTION,
      targetModule: 'payment',
      targetEntityType: 'ProviderIntegration',
      targetEntityId: p.id,
      proposalJson: JSON.stringify(proposal),
      // Payment does not return the current base URL, so only the known fields are recorded.
      currentJson: JSON.stringify({ providerCode: p.providerCode, status: p.status, isConfigured: p.isConfigured }),
      reason,
      riskLevel: 'high'
    });
  }
}

function newKey(): string {
  return globalThis.crypto?.randomUUID?.() ?? `${Date.now()}-${Math.random().toString(36).slice(2)}`;
}
