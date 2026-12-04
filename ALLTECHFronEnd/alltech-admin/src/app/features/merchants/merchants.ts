import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { MerchantStateService } from './merchant-state.service';
import {
  AdminMerchantListItemDto,
  MerchantStatus,
  MerchantRiskTier,
  MerchantKybState
} from '../../shared/models/admin';
import { PagedResult } from '../../shared/models/identity';
import { hasOnboardingDecision } from './merchant-transitions';

const API = 'admin/merchants';

@Component({
  selector: 'app-merchants',
  standalone: true,
  imports: [],
  templateUrl: './merchants.html',
  styleUrl: './merchants.scss'
})
export class Merchants implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  readonly state = inject(MerchantStateService);

  readonly canEdit = this.auth.hasPermission('merchants.edit');
  readonly canApprove = this.auth.hasPermission('merchants.approve');

  readonly MerchantStatus = MerchantStatus;
  readonly MerchantKybState = MerchantKybState;

  readonly page = signal(1);
  readonly pageSizeOptions = [10, 20, 50, 100];
  readonly pageSize = signal(20);
  readonly search = signal('');
  readonly statusFilter = signal('');
  readonly riskFilter = signal('');
  readonly kybFilter = signal('');

  readonly merchants = signal<PagedResult<AdminMerchantListItemDto> | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly fromSeed = signal(false);

  readonly totalPages = computed(() =>
    Math.max(1, this.merchants()?.totalPages ?? 1)
  );

  readonly totalCount = computed(() =>
    this.merchants()?.totalCount ?? 0
  );

  readonly pageNumbers = computed(() => {
    const total = this.totalPages();
    if (total <= 7) return Array.from({ length: total }, (_, i) => i + 1);
    const cur = this.page();
    const pages: (number | '…')[] = [1];
    if (cur > 3) pages.push('…');
    for (let p = Math.max(2, cur - 1); p <= Math.min(total - 1, cur + 1); p++) pages.push(p);
    if (cur < total - 2) pages.push('…');
    pages.push(total);
    return pages;
  });

  readonly rangeStart = computed(() =>
    this.totalCount() === 0 ? 0 : (this.page() - 1) * this.pageSize() + 1
  );

  readonly rangeEnd = computed(() =>
    Math.min(this.page() * this.pageSize(), this.totalCount())
  );

  readonly hasOnboardingDecision = hasOnboardingDecision;

  readonly selectedMerchant = signal<AdminMerchantListItemDto | null>(null);
  readonly drawerOpen = signal(false);

  readonly statuses = Object.values(MerchantStatus);
  readonly riskTiers = Object.values(MerchantRiskTier);
  readonly kybStates = Object.values(MerchantKybState);

  ngOnInit(): void {
    const qp = this.route.snapshot.queryParamMap;
    const pParam = qp.get('page');
    const sParam = qp.get('search');
    const statusParam = qp.get('status');
    const riskParam = qp.get('risk');
    const kybParam = qp.get('kyb');

    if (pParam || sParam !== null || statusParam !== null || riskParam !== null || kybParam !== null) {
      if (pParam) this.page.set(Math.max(1, parseInt(pParam, 10) || 1));
      if (sParam !== null) this.search.set(sParam);
      if (statusParam !== null) this.statusFilter.set(statusParam);
      if (riskParam !== null) this.riskFilter.set(riskParam);
      if (kybParam !== null) this.kybFilter.set(kybParam);
      this.syncStateService();
    } else {
      this.page.set(this.state.page());
      this.search.set(this.state.search());
      this.statusFilter.set(this.state.statusFilter());
      this.riskFilter.set(this.state.riskFilter());
      this.kybFilter.set(this.state.kybFilter());
      this.updateUrlQueryParams();
    }

    this.load();
  }

  private syncStateService(): void {
    this.state.setState({
      page: this.page(),
      search: this.search(),
      statusFilter: this.statusFilter(),
      riskFilter: this.riskFilter(),
      kybFilter: this.kybFilter()
    });
  }

  private updateUrlQueryParams(): void {
    const queryParams = this.state.getQueryParams();
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams,
      replaceUrl: true
    });
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.syncStateService();
    this.updateUrlQueryParams();

    this.api.get<PagedResult<AdminMerchantListItemDto>>(API, {
      page: this.page(),
      pageSize: this.pageSize(),
      search: this.search() || undefined,
      status: this.statusFilter() || undefined,
      riskTier: this.riskFilter() || undefined,
      kybState: this.kybFilter() || undefined
    }).subscribe({
      next: r => {
        const data = r.data;
        const kyb = this.kybFilter();
        if (data && kyb) {
          const items = (data.items ?? []).filter(m => m.kybState === kyb);
          this.merchants.set({ ...data, items });
        } else {
          this.merchants.set(data);
        }
        this.fromSeed.set((data as { source?: string } | null)?.source === 'seed');
        this.loading.set(false);
      },
      error: e => {
        this.error.set(ApiService.errorMessage(e));
        this.loading.set(false);
        this.fromSeed.set(false);
      }
    });
  }

  onSearch(): void {
    this.page.set(1);
    this.load();
  }

  onReset(): void {
    this.page.set(1);
    this.search.set('');
    this.statusFilter.set('');
    this.riskFilter.set('');
    this.kybFilter.set('');
    this.load();
  }

  onPageSizeChange(size: string): void {
    this.pageSize.set(Number(size));
    this.page.set(1);
    this.load();
  }

  goToPage(p: number | '…'): void {
    if (p === '…') return;
    this.page.set(Math.min(Math.max(1, p), this.totalPages()));
    this.load();
  }

  prevPage(): void {
    if (this.page() > 1) {
      this.page.update((p) => p - 1);
      this.load();
    }
  }

  nextPage(): void {
    if (this.page() < this.totalPages()) {
      this.page.update((p) => p + 1);
      this.load();
    }
  }

  displayName(m: { legalName?: string | null; name?: string | null } | null): string {
    return m?.legalName || m?.name || '—';
  }

  initial(m: { legalName?: string | null; name?: string | null } | null): string {
    const name = this.displayName(m);
    return name === '—' ? '?' : name.charAt(0).toUpperCase();
  }

  openDetail(m: AdminMerchantListItemDto): void {
    this.selectedMerchant.set(m);
    this.drawerOpen.set(true);
  }

  closeDetail(): void {
    this.drawerOpen.set(false);
    this.selectedMerchant.set(null);
  }

  goToFullDetail(id: string): void {
    this.closeDetail();
    void this.router.navigate(['/merchants', id]);
  }

  /** Decisions are made in the merchant detail Actions tab. */
  openActions(id: string): void {
    this.closeDetail();
    void this.router.navigate(['/merchants', id], { queryParams: { tab: 'actions' } });
  }

  fmtDate(v: string | null | undefined): string {
    if (!v) return '—';
    return new Date(v).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' });
  }

  formatKyb(k?: string | null): string {
    if (!k) return '—';
    if (k === 'NotSubmitted') return 'Not Submitted';
    if (k === 'UnderReview') return 'Under Review';
    if (k === 'RemediationRequired') return 'Remediation';
    return k;
  }

  clearSearch(): void {
    this.search.set('');
    this.onSearch();
  }

  valueOf(e: Event): string {
    return (e.target as HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement).value;
  }
}
