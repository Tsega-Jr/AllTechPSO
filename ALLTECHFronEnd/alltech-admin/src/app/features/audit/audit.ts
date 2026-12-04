import { Component, OnInit, inject, signal, computed } from '@angular/core';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { AdminAuditLogDto, AuditLogDto } from '../../shared/models/admin';
import { PagedResult } from '../../shared/models/identity';

/** identity = Identity's platform log (GET audit); admin = Admin's own log (GET admin/audit). */
type AuditSource = 'identity' | 'admin';

type AuditDetail =
  | { source: 'identity'; row: AuditLogDto }
  | { source: 'admin'; row: AdminAuditLogDto };

@Component({
  selector: 'app-audit',
  standalone: true,
  imports: [],
  templateUrl: './audit.html',
  styleUrl: './audit.scss'
})
export class Audit implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);

  readonly canView = this.auth.hasPermission('audit.view');

  readonly tabs: { key: AuditSource; label: string }[] = [
    { key: 'identity', label: 'Platform (Identity)' },
    { key: 'admin', label: 'Admin actions' }
  ];

  /** Admin action prefixes written by AdminAuditWriter callers; the API filters with StartsWith. */
  readonly adminAreas: { value: string; label: string }[] = [
    { value: 'approval.', label: 'Approvals' },
    { value: 'fee.', label: 'Fee plans & overrides' },
    { value: 'provider_fee.', label: 'Provider fees' }
  ];

  readonly source = signal<AuditSource>('identity');
  readonly page = signal(1);
  readonly pageSize = signal(10);
  readonly pageSizeOptions = [5, 10, 20, 50, 100];
  readonly search = signal('');
  readonly moduleFilter = signal('');
  readonly actorTypeFilter = signal('');
  readonly areaFilter = signal('');
  readonly identityItems = signal<PagedResult<AuditLogDto> | null>(null);
  readonly adminItems = signal<PagedResult<AdminAuditLogDto> | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly detail = signal<AuditDetail | null>(null);
  readonly detailOpen = signal(false);

  private readonly current = computed(() =>
    this.source() === 'identity' ? this.identityItems() : this.adminItems()
  );

  readonly hasLoaded = computed(() => this.current() !== null);

  readonly totalPages = computed(() =>
    Math.max(1, this.current()?.totalPages ?? 1)
  );

  readonly totalCount = computed(() =>
    this.current()?.totalCount ?? 0
  );

  readonly pageNumbers = computed(() => {
    const total = this.totalPages();
    if (total <= 7) return Array.from({ length: total }, (_, i) => i + 1);
    const cur   = this.page();
    const pages: (number | '…')[] = [1];
    if (cur > 3)              pages.push('…');
    for (let p = Math.max(2, cur - 1); p <= Math.min(total - 1, cur + 1); p++) pages.push(p);
    if (cur < total - 2)      pages.push('…');
    pages.push(total);
    return pages;
  });

  readonly rangeStart = computed(() =>
    this.totalCount() === 0 ? 0 : (this.page() - 1) * this.pageSize() + 1
  );

  readonly rangeEnd = computed(() =>
    Math.min(this.page() * this.pageSize(), this.totalCount())
  );

  ngOnInit(): void { if (this.canView) this.load(); }

  setTab(key: AuditSource): void {
    if (this.source() === key) return;
    this.source.set(key);
    this.closeDetail();
    this.resetFilters();
  }

  resetFilters(): void {
    this.search.set('');
    this.moduleFilter.set('');
    this.actorTypeFilter.set('');
    this.areaFilter.set('');
    this.onSearch();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);

    if (this.source() === 'identity') {
      this.api.get<PagedResult<AuditLogDto>>('audit', {
        page: this.page(),
        pageSize: this.pageSize(),
        search: this.search() || undefined,
        module: this.moduleFilter() || undefined,
        actorType: this.actorTypeFilter() || undefined
      }).subscribe({
        next: r => { this.identityItems.set(r.data); this.loading.set(false); },
        error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); }
      });
      return;
    }

    this.api.get<PagedResult<AdminAuditLogDto>>('admin/audit', {
      page: this.page(),
      pageSize: this.pageSize(),
      search: this.search() || undefined,
      action: this.areaFilter() || undefined
    }).subscribe({
      next: r => { this.adminItems.set(r.data); this.loading.set(false); },
      error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); }
    });
  }

  onSearch(): void { this.page.set(1); this.load(); }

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

  openIdentityDetail(row: AuditLogDto): void { this.detail.set({ source: 'identity', row }); this.detailOpen.set(true); }
  openAdminDetail(row: AdminAuditLogDto): void { this.detail.set({ source: 'admin', row }); this.detailOpen.set(true); }
  closeDetail(): void { this.detailOpen.set(false); this.detail.set(null); }

  /** Maps Admin's "success" to the status-pill value that renders green. */
  outcomeStatus(outcome: string): string {
    return outcome === 'success' ? 'succeeded' : outcome;
  }

  shortId(id: string | null): string {
    return id ? id.slice(0, 8) + '…' : '';
  }

  fmtDate(v: string | null): string {
    if (!v) return '—';
    return new Date(v).toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', second: '2-digit' });
  }

  valueOf(e: Event): string { return (e.target as HTMLInputElement | HTMLSelectElement).value; }
}
