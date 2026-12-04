import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { OwnerUnavailable } from '../../shared/components/owner-unavailable/owner-unavailable';
import { ApprovalDto } from '../../shared/models/approval';
import {
  IntegrationHealthDto,
  ProviderCapabilityDto,
  ProviderCredentialDto,
  ProviderEndpointDto,
  ProviderIntegrationDto
} from '../../shared/models/provider';
import { actionLabel } from '../approvals/approval-format';
import { FeeReasonDialog } from '../fees/fee-reason-dialog';
import { FinBadge } from '../finance/finance-ui';
import { approvalLabel, approvalTone, humanize, when } from '../finance/finance-format';
import { ConfigSubmit, ProviderConfigDialog } from './provider-config-dialog';
import {
  AVAILABILITY_ACTION,
  AvailabilityAction,
  LIVE_CONFIG_ACTION,
  PROVIDERS_CONFIGURE,
  availabilityActions,
  capabilityRows,
  configurationNeedsApproval,
  isSupportedAdapter,
  percent,
  statusTone,
  typeLabel
} from './provider-format';
import { ProvidersService } from './providers.service';

/** A sub-list that loads on its own, so one failing Payment API does not blank the page. */
interface Part<T> {
  rows: T[] | null;
  error: string | null;
}

const LOADING = { rows: null, error: null };

@Component({
  selector: 'app-provider-detail',
  standalone: true,
  imports: [RouterLink, FinBadge, FeeReasonDialog, OwnerUnavailable, ProviderConfigDialog],
  templateUrl: './provider-detail.html',
  styleUrls: ['../finance/finance.scss', './providers.scss']
})
export class ProviderDetail implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly service = inject(ProvidersService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);

  readonly typeLabel = typeLabel;
  readonly statusTone = statusTone;
  readonly percent = percent;
  readonly when = when;
  readonly humanize = humanize;
  readonly actionLabel = actionLabel;
  readonly approvalLabel = approvalLabel;
  readonly approvalTone = approvalTone;
  readonly AVAILABILITY_ACTION = AVAILABILITY_ACTION;
  readonly LIVE_CONFIG_ACTION = LIVE_CONFIG_ACTION;

  readonly id = signal('');
  readonly provider = signal<ProviderIntegrationDto | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly unavailable = signal(false);

  readonly capabilities = signal<Part<ProviderCapabilityDto>>(LOADING);
  readonly endpoints = signal<Part<ProviderEndpointDto>>(LOADING);
  readonly credentials = signal<Part<ProviderCredentialDto>>(LOADING);
  readonly approvals = signal<ApprovalDto[]>([]);

  readonly health = signal<IntegrationHealthDto | null>(null);
  readonly checking = signal(false);

  readonly pendingAvailability = signal<AvailabilityAction | null>(null);
  readonly editingConfig = signal(false);
  readonly submitting = signal(false);
  /** Base URL Payment echoed back after a direct save; the GET API does not return it. */
  readonly knownBaseUrl = signal<string | null>(null);

  readonly canConfigure = computed(() => this.auth.hasPermission(PROVIDERS_CONFIGURE));
  readonly supported = computed(() => isSupportedAdapter(this.provider()?.providerCode));
  readonly capabilityList = computed(() => capabilityRows(this.capabilities().rows ?? []));
  readonly availability = computed(() => {
    const p = this.provider();
    return p ? availabilityActions(p) : [];
  });
  readonly needsApproval = computed(() => {
    const p = this.provider();
    return p ? configurationNeedsApproval(p) : false;
  });
  readonly pendingApprovals = computed(() => this.approvals().filter(a => a.status === 'pending'));

  ngOnInit(): void {
    this.id.set(this.route.snapshot.paramMap.get('id') ?? '');
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.unavailable.set(false);
    this.service.get(this.id()).subscribe({
      next: r => {
        this.provider.set(r.data ?? null);
        this.loading.set(false);
        if (r.data) this.loadParts(r.data.id);
      },
      error: e => {
        this.loading.set(false);
        if (ApiService.isOwnerUnavailable(e)) this.unavailable.set(true);
        else this.error.set(ApiService.errorMessage(e));
      }
    });
  }

  runHealthCheck(): void {
    const p = this.provider();
    if (!p || this.checking()) return;
    this.checking.set(true);
    this.service.runHealthCheck(p.id).subscribe({
      next: r => {
        this.health.set(r.data ?? null);
        this.checking.set(false);
      },
      error: e => {
        this.checking.set(false);
        this.toast.show(ApiService.errorMessage(e), 'error', 'Health check failed');
      }
    });
  }

  isPending(actionType: string): boolean {
    return this.pendingApprovals().some(a => a.actionType === actionType);
  }

  askAvailability(action: AvailabilityAction): void {
    if (action.blockedReason || this.isPending(AVAILABILITY_ACTION)) return;
    this.pendingAvailability.set(action);
  }

  submitAvailability(reason: string): void {
    const p = this.provider();
    const action = this.pendingAvailability();
    if (!p || !action) return;
    this.submitting.set(true);
    this.service.requestAvailability(p, action.target, reason).subscribe({
      next: () => {
        this.submitting.set(false);
        this.pendingAvailability.set(null);
        this.toast.show('Approval requested. Payment applies the change once it is approved.', 'success');
        this.refreshApprovals();
      },
      error: e => {
        this.submitting.set(false);
        this.toast.show(ApiService.errorMessage(e), 'error', 'Could not request approval');
      }
    });
  }

  submitConfig(submit: ConfigSubmit): void {
    const p = this.provider();
    if (!p) return;
    this.submitting.set(true);

    if (submit.reason !== null) {
      this.service.requestLiveConfiguration(p, submit.change, submit.reason).subscribe({
        next: () => {
          this.submitting.set(false);
          this.editingConfig.set(false);
          this.toast.show('Approval requested. Payment applies the change once it is approved.', 'success');
          this.refreshApprovals();
        },
        error: e => {
          this.submitting.set(false);
          this.toast.show(ApiService.errorMessage(e), 'error', 'Could not request approval');
        }
      });
      return;
    }

    this.service.configure(p.id, submit.change).subscribe({
      next: r => {
        this.submitting.set(false);
        this.editingConfig.set(false);
        const saved = r.data;
        if (saved) {
          this.provider.set({
            id: saved.id,
            providerCode: saved.providerCode,
            displayName: saved.displayName,
            providerType: saved.providerType,
            status: saved.status,
            isConfigured: saved.isConfigured
          });
          this.knownBaseUrl.set(saved.baseUrl);
        }
        this.toast.show('Configuration saved.', 'success');
      },
      error: e => {
        this.submitting.set(false);
        this.toast.show(ApiService.errorMessage(e), 'error', 'Could not save configuration');
      }
    });
  }

  private loadParts(id: string): void {
    this.capabilities.set(LOADING);
    this.endpoints.set(LOADING);
    this.credentials.set(LOADING);
    this.service.capabilities(id).subscribe({
      next: r => this.capabilities.set({ rows: r.data ?? [], error: null }),
      error: e => this.capabilities.set({ rows: [], error: ApiService.errorMessage(e) })
    });
    this.service.endpoints(id).subscribe({
      next: r => this.endpoints.set({ rows: r.data ?? [], error: null }),
      error: e => this.endpoints.set({ rows: [], error: ApiService.errorMessage(e) })
    });
    this.service.credentials(id).subscribe({
      next: r => this.credentials.set({ rows: r.data ?? [], error: null }),
      error: e => this.credentials.set({ rows: [], error: ApiService.errorMessage(e) })
    });
    this.service.healthAll().subscribe({
      next: r => this.health.set((r.data ?? []).find(h => h.integrationId === id) ?? null),
      error: () => this.health.set(null)
    });
    this.refreshApprovals();
  }

  private refreshApprovals(): void {
    this.service.approvalsFor(this.id()).subscribe({
      next: rows => this.approvals.set(rows),
      error: () => this.approvals.set([])
    });
  }
}
