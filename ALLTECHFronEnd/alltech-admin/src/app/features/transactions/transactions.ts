import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { TitleCasePipe, UpperCasePipe } from '@angular/common';
import { ActivatedRoute } from '@angular/router';
import { catchError, debounceTime, distinctUntilChanged, of, Subject, switchMap } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
import { MerchantNameCache } from '../../core/services/merchant-names.service';
import {
  AdminRefundDto,
  AdminTransactionDetailDto,
  AdminTransactionDto,
  AdminTransactionPage
} from '../../shared/models/payment';
import { AdminMerchantListItemDto } from '../../shared/models/admin';
import { PagedResult } from '../../shared/models/identity';
import { ReportExport } from '../finance/report-export/report-export';

/** Payment transaction statuses offered as filters (also used by the merchant detail Transactions tab). */
export const TRANSACTION_STATUSES: readonly string[] = [
  'pending', 'requires_action', 'authorized', 'captured', 'succeeded',
  'failed', 'canceled', 'refunded', 'partially_refunded'
];

@Component({
  selector: 'app-transactions',
  standalone: true,
  imports: [TitleCasePipe, UpperCasePipe, ReportExport],
  templateUrl: './transactions.html',
  styleUrl: './transactions.scss'
})
export class Transactions implements OnInit {
  private readonly api = inject(ApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly merchantSearchChanges = new Subject<string>();
  private readonly merchantCache = inject(MerchantNameCache);

  readonly page = signal(1);
  readonly pageSize = signal(10);
  readonly pageSizeOptions = [10, 25, 50, 100];
  readonly search = signal('');
  readonly merchantSearch = signal('');
  readonly merchantId = signal('');
  readonly merchants = signal<AdminMerchantListItemDto[]>([]);
  readonly merchantPickerOpen = signal(false);
  readonly merchantLookupLoading = signal(false);
  readonly merchantLookupError = signal<string | null>(null);
  readonly merchantNamesError = signal<string | null>(null);
  readonly status = signal('');
  readonly type = signal('');
  readonly provider = signal('');
  readonly currency = signal('');
  readonly startDate = signal('');
  readonly endDate = signal('');
  readonly advancedFiltersOpen = signal(false);

  readonly transactions = signal<AdminTransactionPage | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly exportBusy = signal(false);
  readonly exportError = signal<string | null>(null);

  readonly selectedTransaction = signal<AdminTransactionDto | null>(null);
  readonly detail = signal<AdminTransactionDetailDto | null>(null);
  readonly refunds = signal<AdminRefundDto[]>([]);
  readonly detailLoading = signal(false);
  readonly detailError = signal<string | null>(null);
  readonly refundsLoading = signal(false);
  readonly refundsError = signal<string | null>(null);

  readonly statuses = TRANSACTION_STATUSES;
  readonly types = ['charge', 'authorization', 'capture', 'void', 'refund', 'payout', 'adjustment'];

  readonly totalPages = computed(() => Math.max(1, this.transactions()?.totalPages ?? 1));
  readonly totalCount = computed(() => this.transactions()?.totalCount ?? 0);
  readonly currentPageItems = computed(() => this.transactions()?.items ?? []);
  readonly successCount = computed(() =>
    this.currentPageItems().filter(item => ['succeeded', 'captured', 'authorized'].includes(item.status.toLowerCase())).length
  );
  readonly failedCount = computed(() =>
    this.currentPageItems().filter(item => ['failed', 'canceled'].includes(item.status.toLowerCase())).length
  );
  readonly pageVolume = computed(() => {
    const totals = new Map<string, number>();
    for (const transaction of this.currentPageItems()) {
      totals.set(transaction.currency, (totals.get(transaction.currency) ?? 0) + transaction.amount);
    }
    if (totals.size === 0) return { value: '—', note: 'Current page' };
    if (totals.size > 1) return { value: `${totals.size} currencies`, note: 'Current page total' };
    const [code, amount] = [...totals.entries()][0];
    return { value: this.money(amount, code), note: 'Current page total' };
  });
  readonly successRate = computed(() => {
    const count = this.currentPageItems().length;
    return count ? Math.round((this.successCount() / count) * 100) : 0;
  });
  readonly pageNumbers = computed(() => {
    const total = this.totalPages();
    if (total <= 7) return Array.from({ length: total }, (_, i) => i + 1);
    const current = this.page();
    const pages: (number | '…')[] = [1];
    if (current > 3) pages.push('…');
    for (let value = Math.max(2, current - 1); value <= Math.min(total - 1, current + 1); value++) {
      pages.push(value);
    }
    if (current < total - 2) pages.push('…');
    pages.push(total);
    return pages;
  });
  readonly rangeStart = computed(() => this.totalCount() === 0 ? 0 : (this.page() - 1) * this.pageSize() + 1);
  readonly rangeEnd = computed(() => Math.min(this.page() * this.pageSize(), this.totalCount()));

  ngOnInit(): void {
    this.merchantSearchChanges.pipe(
      debounceTime(250),
      distinctUntilChanged(),
      switchMap(search => {
        this.merchantLookupLoading.set(true);
        this.merchantLookupError.set(null);
        return this.api.get<PagedResult<AdminMerchantListItemDto>>('admin/merchants', {
          page: 1,
          pageSize: 20,
          search: search || undefined
        }).pipe(catchError(error => {
          this.merchantLookupError.set(ApiService.errorMessage(error));
          return of(null);
        }));
      })
    ).subscribe(response => {
      this.merchants.set(response?.data?.items ?? []);
      this.merchantLookupLoading.set(false);
    });
    this.merchantSearchChanges.next('');
    this.applyDeepLink();
    this.load();
  }

  /**
   * ?merchantId= pre-selects the merchant filter and ?transaction= opens that transaction's detail
   * (used by the merchant detail Transactions tab).
   */
  private applyDeepLink(): void {
    const params = this.route.snapshot.queryParamMap;
    const merchantId = params.get('merchantId');
    if (merchantId) {
      this.merchantId.set(merchantId);
      this.merchantSearch.set(this.merchantCache.name(merchantId));
      this.merchantCache.load([merchantId]).subscribe(() => {
        if (this.merchantId() === merchantId) this.merchantSearch.set(this.merchantCache.name(merchantId));
      });
    }
    const transactionId = params.get('transaction');
    if (transactionId) this.openDetailById(transactionId);
  }

  /** Opens the detail drawer for a transaction that may not be on the current page. */
  openDetailById(id: string): void {
    this.detailError.set(null);
    this.detailLoading.set(true);
    this.api.get<AdminTransactionDetailDto>(`admin/transactions/${id}`).subscribe({
      next: response => {
        const transaction = response.data?.transaction;
        if (transaction) {
          this.openDetail(transaction);
        } else {
          this.detailLoading.set(false);
        }
      },
      error: error => {
        this.detailLoading.set(false);
        this.error.set(ApiService.errorMessage(error));
      }
    });
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.get<AdminTransactionPage>('admin/transactions', {
      pageNumber: this.page(),
      pageSize: this.pageSize(),
      search: this.search().trim() || undefined,
      merchantId: this.merchantId() || undefined,
      status: this.status() || undefined,
      type: this.type() || undefined,
      provider: this.provider().trim() || undefined,
      currency: this.currency().trim().toUpperCase() || undefined,
      startDate: this.toDateBoundary(this.startDate(), false),
      endDate: this.toDateBoundary(this.endDate(), true),
      sortBy: 'createdAtUtc',
      sortDirection: 'desc'
    }).subscribe({
      next: response => {
        this.transactions.set(response.data);
        this.loading.set(false);
        this.loadMerchantNames(response.data?.items ?? []);
      },
      error: error => {
        this.error.set(ApiService.errorMessage(error));
        this.loading.set(false);
      }
    });
  }

  applyFilters(event: Event): void {
    event.preventDefault();
    this.page.set(1);
    this.load();
  }

  clearFilters(): void {
    this.search.set('');
    this.merchantSearch.set('');
    this.merchantId.set('');
    this.merchantPickerOpen.set(false);
    this.merchantSearchChanges.next('');
    this.status.set('');
    this.type.set('');
    this.provider.set('');
    this.currency.set('');
    this.startDate.set('');
    this.endDate.set('');
    this.advancedFiltersOpen.set(false);
    this.page.set(1);
    this.load();
  }

  changePageSize(event: Event): void {
    const size = Number(this.valueOf(event));
    if (!this.pageSizeOptions.includes(size)) return;
    this.pageSize.set(size);
    this.page.set(1);
    this.load();
  }

  goToPage(value: number | '…'): void {
    if (value === '…') return;
    this.page.set(Math.min(Math.max(1, value), this.totalPages()));
    this.load();
  }

  exportCsv(): void {
    if (this.exportBusy()) return;
    this.exportBusy.set(true);
    this.exportError.set(null);
    this.api.getBlob('admin/transactions/export', {
      search: this.search().trim() || undefined,
      merchantId: this.merchantId() || undefined,
      status: this.status() || undefined,
      type: this.type() || undefined,
      provider: this.provider().trim() || undefined,
      currency: this.currency().trim().toUpperCase() || undefined,
      startDate: this.toDateBoundary(this.startDate(), false),
      endDate: this.toDateBoundary(this.endDate(), true),
      sortBy: 'createdAtUtc',
      sortDirection: 'desc'
    }).subscribe({
      next: blob => {
        const url = URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = url;
        link.download = 'transactions.csv';
        link.click();
        URL.revokeObjectURL(url);
        this.exportBusy.set(false);
      },
      error: error => {
        this.exportError.set(ApiService.errorMessage(error));
        this.exportBusy.set(false);
      }
    });
  }

  openDetail(transaction: AdminTransactionDto): void {
    this.selectedTransaction.set(transaction);
    this.detail.set(null);
    this.refunds.set([]);
    this.detailError.set(null);
    this.refundsError.set(null);
    this.detailLoading.set(true);
    this.refundsLoading.set(true);

    this.api.get<AdminTransactionDetailDto>(`admin/transactions/${transaction.id}`).subscribe({
      next: response => {
        if (this.selectedTransaction()?.id !== transaction.id) return;
        this.detail.set(response.data);
        this.detailLoading.set(false);
      },
      error: error => {
        if (this.selectedTransaction()?.id !== transaction.id) return;
        this.detailError.set(ApiService.errorMessage(error));
        this.detailLoading.set(false);
      }
    });
    this.api.list<AdminRefundDto>(`admin/transactions/${transaction.id}/refunds`).subscribe({
      next: response => {
        if (this.selectedTransaction()?.id !== transaction.id) return;
        this.refunds.set(response.data ?? []);
        this.refundsLoading.set(false);
      },
      error: error => {
        if (this.selectedTransaction()?.id !== transaction.id) return;
        this.refundsError.set(ApiService.errorMessage(error));
        this.refundsLoading.set(false);
      }
    });
  }

  closeDetail(): void {
    this.selectedTransaction.set(null);
    this.detail.set(null);
  }

  money(amount: number | null | undefined, currency: string | null | undefined): string {
    if (amount === null || amount === undefined) return '—';
    return `${currency ?? 'ETB'} ${amount.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;
  }

  fmtDate(value: string | null | undefined): string {
    if (!value) return '—';
    return new Date(value).toLocaleString('en-GB', {
      day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit'
    });
  }

  shortId(value: string): string {
    return value.slice(0, 8);
  }

  merchantName(id: string): string {
    return this.merchantCache.name(id);
  }

  onMerchantSearch(event: Event): void {
    const value = this.valueOf(event);
    this.merchantSearch.set(value);
    this.merchantPickerOpen.set(true);
    this.merchantLookupError.set(null);
    if (this.merchantId()) this.merchantId.set('');
    this.merchantSearchChanges.next(value.trim());
  }

  selectMerchant(merchant: AdminMerchantListItemDto): void {
    const name = merchant.legalName || merchant.name;
    this.merchantId.set(merchant.id);
    this.merchantSearch.set(name);
    this.merchantPickerOpen.set(false);
    this.merchantCache.remember(merchant.id, name);
  }

  clearMerchantSelection(): void {
    this.merchantId.set('');
    this.merchantSearch.set('');
    this.merchantPickerOpen.set(false);
    this.merchantSearchChanges.next('');
  }

  private loadMerchantNames(items: AdminTransactionDto[]): void {
    this.merchantCache.load(items.map(item => item.merchantId)).subscribe(failed => {
      this.merchantNamesError.set(failed
        ? `Could not load names for ${failed} merchant${failed === 1 ? '' : 's'}; IDs are shown where names are unavailable.`
        : null);
    });
  }


  statusTone(status: string): string {
    if (['succeeded', 'captured', 'authorized'].includes(status.toLowerCase())) return 'success';
    if (['pending', 'requires_action', 'unknown'].includes(status.toLowerCase())) return 'pending';
    if (['failed', 'canceled'].includes(status.toLowerCase())) return 'failed';
    return 'neutral';
  }

  valueOf(event: Event): string {
    return (event.target as HTMLInputElement | HTMLSelectElement).value;
  }

  activeFilterCount(): number {
    return [this.merchantId(), this.status(), this.type(), this.provider().trim(), this.currency().trim(), this.startDate(), this.endDate()]
      .filter(Boolean).length;
  }

  private toDateBoundary(value: string, endOfDay: boolean): string | undefined {
    if (!value) return undefined;
    const date = new Date(`${value}T${endOfDay ? '23:59:59.999' : '00:00:00'}`);
    return date.toISOString();
  }
}
