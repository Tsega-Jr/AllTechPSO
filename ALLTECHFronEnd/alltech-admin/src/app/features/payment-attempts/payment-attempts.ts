import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { TitleCasePipe, UpperCasePipe } from '@angular/common';
import { ApiService } from '../../core/services/api.service';
import {
  AdminPaymentAttemptListDto,
  AdminPaymentAttemptPage
} from '../../shared/models/payment';

@Component({
  selector: 'app-payment-attempts',
  standalone: true,
  imports: [TitleCasePipe, UpperCasePipe],
  templateUrl: './payment-attempts.html',
  styleUrl: './payment-attempts.scss'
})
export class PaymentAttempts implements OnInit {
  private readonly api = inject(ApiService);

  readonly page = signal(1);
  readonly pageSize = signal(10);
  readonly pageSizeOptions = [10, 25, 50];
  readonly search = signal('');
  readonly attemptStatus = signal('');
  readonly transactionType = signal('');
  readonly provider = signal('');
  readonly currency = signal('');
  readonly startDate = signal('');
  readonly endDate = signal('');
  readonly advancedFiltersOpen = signal(false);

  readonly attemptPage = signal<AdminPaymentAttemptPage | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly selectedAttempt = signal<AdminPaymentAttemptListDto | null>(null);

  readonly attemptStatuses = [
    'pending', 'requires_action', 'authorized', 'captured', 'success',
    'succeeded', 'failed', 'canceled', 'timeout', 'unknown'
  ];
  readonly transactionTypes = ['charge', 'authorization', 'capture', 'void', 'refund', 'payout', 'adjustment'];
  readonly attempts = computed(() => this.attemptPage()?.items ?? []);
  readonly totalCount = computed(() => this.attemptPage()?.totalCount ?? 0);
  readonly totalPages = computed(() => Math.max(1, this.attemptPage()?.totalPages ?? 1));
  readonly filteredAttempts = computed(() => this.attempts());
  readonly successfulCount = computed(() =>
    this.attempts().filter(attempt =>
      ['success', 'succeeded', 'completed', 'authorized', 'captured'].includes(attempt.status.toLowerCase())
    ).length
  );
  readonly failedCount = computed(() =>
    this.attempts().filter(attempt => ['failed', 'error', 'canceled'].includes(attempt.status.toLowerCase())).length
  );
  readonly pendingCount = computed(() =>
    this.attempts().filter(attempt =>
      ['pending', 'processing', 'requires_action', 'timeout', 'unknown'].includes(attempt.status.toLowerCase())
    ).length
  );
  readonly pageVolume = computed(() => {
    const amounts = new Map<string, number>();
    for (const attempt of this.attempts()) {
      amounts.set(attempt.currency, (amounts.get(attempt.currency) ?? 0) + attempt.amount);
    }
    if (!amounts.size) return '—';
    if (amounts.size > 1) return `${amounts.size} currencies`;
    const [code, amount] = [...amounts.entries()][0];
    return this.money(amount, code);
  });
  readonly rangeStart = computed(() => this.totalCount() === 0 ? 0 : (this.page() - 1) * this.pageSize() + 1);
  readonly rangeEnd = computed(() => Math.min(this.page() * this.pageSize(), this.totalCount()));
  readonly pageNumbers = computed(() => {
    const total = this.totalPages();
    if (total <= 7) return Array.from({ length: total }, (_, index) => index + 1);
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

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.get<AdminPaymentAttemptPage>('admin/transactions/attempts', {
      pageNumber: this.page(),
      pageSize: this.pageSize(),
      search: this.search().trim() || undefined,
      status: this.attemptStatus() || undefined,
      type: this.transactionType() || undefined,
      provider: this.provider().trim() || undefined,
      currency: this.currency().trim().toUpperCase() || undefined,
      startDate: this.toDateBoundary(this.startDate(), false),
      endDate: this.toDateBoundary(this.endDate(), true),
      sortBy: 'startedAt',
      sortDirection: 'desc'
    }).subscribe({
      next: response => {
        this.attemptPage.set(response.data);
        this.loading.set(false);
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
    this.attemptStatus.set('');
    this.transactionType.set('');
    this.provider.set('');
    this.currency.set('');
    this.startDate.set('');
    this.endDate.set('');
    this.advancedFiltersOpen.set(false);
    this.page.set(1);
    this.load();
  }

  goToPage(value: number | '…'): void {
    if (value === '…') return;
    this.page.set(Math.min(Math.max(1, value), this.totalPages()));
    this.load();
  }

  changePageSize(event: Event): void {
    const size = Number(this.valueOf(event));
    if (!this.pageSizeOptions.includes(size)) return;
    this.pageSize.set(size);
    this.page.set(1);
    this.load();
  }

  openDetail(attempt: AdminPaymentAttemptListDto): void {
    this.selectedAttempt.set(attempt);
  }

  closeDetail(): void {
    this.selectedAttempt.set(null);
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

  statusTone(status: string): string {
    const value = status.toLowerCase();
    if (['success', 'succeeded', 'completed', 'authorized', 'captured'].includes(value)) return 'success';
    if (['pending', 'processing', 'requires_action', 'timeout', 'unknown'].includes(value)) return 'pending';
    if (['failed', 'error', 'canceled'].includes(value)) return 'failed';
    return 'neutral';
  }

  activeFilterCount(): number {
    return [
      this.attemptStatus(), this.transactionType(), this.provider().trim(),
      this.currency().trim(), this.startDate(), this.endDate()
    ].filter(Boolean).length;
  }

  valueOf(event: Event): string {
    return (event.target as HTMLInputElement | HTMLSelectElement).value;
  }

  private toDateBoundary(value: string, endOfDay: boolean): string | undefined {
    if (!value) return undefined;
    const date = new Date(`${value}T${endOfDay ? '23:59:59.999' : '00:00:00'}`);
    return date.toISOString();
  }
}
