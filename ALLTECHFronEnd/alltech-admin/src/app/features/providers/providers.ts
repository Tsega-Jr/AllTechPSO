import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { OwnerUnavailable } from '../../shared/components/owner-unavailable/owner-unavailable';
import { ApprovalDto } from '../../shared/models/approval';
import { IntegrationHealthDto, ProviderIntegrationDto } from '../../shared/models/provider';
import { FinBadge } from '../finance/finance-ui';
import { when } from '../finance/finance-format';
import {
  PROVIDERS_CONFIGURE,
  SUPPORTED_ADAPTERS,
  isSupportedAdapter,
  percent,
  statusTone,
  typeLabel
} from './provider-format';
import { ProvidersService } from './providers.service';

interface ProviderRow {
  provider: ProviderIntegrationDto;
  supported: boolean;
  health: IntegrationHealthDto | null;
  pending: ApprovalDto[];
}

@Component({
  selector: 'app-providers',
  standalone: true,
  imports: [FinBadge, OwnerUnavailable],
  templateUrl: './providers.html',
  styleUrls: ['../finance/finance.scss', './providers.scss']
})
export class Providers implements OnInit {
  private readonly service = inject(ProvidersService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  readonly typeLabel = typeLabel;
  readonly statusTone = statusTone;
  readonly percent = percent;
  readonly when = when;
  readonly adapters = SUPPORTED_ADAPTERS;

  readonly providers = signal<ProviderIntegrationDto[]>([]);
  readonly health = signal<Record<string, IntegrationHealthDto>>({});
  readonly pending = signal<Record<string, ApprovalDto[]>>({});
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly unavailable = signal(false);

  readonly search = signal('');
  readonly typeFilter = signal('');
  readonly statusFilter = signal('');

  readonly canConfigure = computed(() => this.auth.hasPermission(PROVIDERS_CONFIGURE));

  readonly rows = computed<ProviderRow[]>(() => {
    const q = this.search().trim().toLowerCase();
    const type = this.typeFilter();
    const status = this.statusFilter();
    return this.providers()
      .filter(p => !q || p.providerCode.toLowerCase().includes(q) || p.displayName.toLowerCase().includes(q))
      .filter(p => !type || p.providerType === type)
      .filter(p => !status || p.status === status)
      .map(p => ({
        provider: p,
        supported: isSupportedAdapter(p.providerCode),
        health: this.health()[p.id] ?? null,
        pending: this.pending()[p.id] ?? []
      }));
  });

  readonly counts = computed(() => {
    const all = this.providers();
    return {
      total: all.length,
      active: all.filter(p => p.status === 'Active').length,
      attention: all.filter(p => p.status === 'Degraded' || p.status === 'Error' || p.status === 'Maintenance').length,
      notConfigured: all.filter(p => !p.isConfigured).length
    };
  });

  /** Adapters Payment supports that have not been registered yet. */
  readonly unregistered = computed(() => {
    const codes = new Set(this.providers().map(p => p.providerCode.toUpperCase()));
    return this.adapters.filter(a => !codes.has(a.code));
  });

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.unavailable.set(false);
    this.service.list().subscribe({
      next: r => {
        const rows = r.data ?? [];
        this.providers.set(rows);
        this.loading.set(false);
        if (rows.length) this.loadExtras(rows.map(p => p.id));
      },
      error: e => {
        this.providers.set([]);
        this.loading.set(false);
        if (ApiService.isOwnerUnavailable(e)) this.unavailable.set(true);
        else this.error.set(ApiService.errorMessage(e));
      }
    });
  }

  open(row: ProviderRow): void {
    this.router.navigate(['/providers', row.provider.id]);
  }

  inputValue(event: Event): string {
    return (event.target as HTMLInputElement | HTMLSelectElement).value;
  }

  private loadExtras(ids: string[]): void {
    // Health and approvals are supporting detail: the list still works if either fails.
    this.service.healthAll().subscribe({
      next: r => {
        const byId: Record<string, IntegrationHealthDto> = {};
        for (const h of r.data ?? []) byId[h.integrationId] = h;
        this.health.set(byId);
      },
      error: () => this.health.set({})
    });
    this.service.pendingApprovals(ids).subscribe({
      next: byId => this.pending.set(byId),
      error: () => this.pending.set({})
    });
  }
}
