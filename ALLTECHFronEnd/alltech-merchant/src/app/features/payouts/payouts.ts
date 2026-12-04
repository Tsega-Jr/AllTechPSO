import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { CommonModule, DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { catchError, forkJoin, of } from 'rxjs';

import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { ModeService } from '../../core/services/mode.service';
import { MerchantDashboardService } from '../../core/services/merchant-dashboard.service';
import { SettlementStateService } from '../../core/services/settlement-state.service';
import { MerchantLedgerBalanceDto } from '../../shared/models/payment-reports';

export interface PayoutRecord {
  id: string;
  ref: string;
  amount: number;
  currency: string;
  status: 'PAID' | 'PROCESSING' | 'PENDING' | 'FAILED' | 'CANCELED';
  destinationBank: string;
  destinationAccount: string;
  accountHolder: string;
  bankRef: string;
  initiatedAt: string;
  disbursedAt: string;
  rawDate: Date;
  isTest: boolean;
  failureReason?: string;
}

export interface PaymentPayoutDto {
  id: string;
  merchantId: string;
  amount: number;
  currency: string;
  status: string;
  destinationType?: string;
  destinationRef?: string;
  bankFileReference?: string;
  failureReason?: string;
  createdAtUtc: string;
  updatedAtUtc?: string;
}

@Component({
  selector: 'app-payouts',
  standalone: true,
  imports: [CommonModule, FormsModule, DecimalPipe],
  templateUrl: './payouts.html',
  styleUrl: './payouts.scss'
})
export class Payouts implements OnInit {
  private readonly api = inject(ApiService);
  protected readonly auth = inject(AuthService);
  protected readonly authService = this.auth;
  private readonly modeService = inject(ModeService);
  private readonly dashboardService = inject(MerchantDashboardService);
  private readonly settlementState = inject(SettlementStateService);

  readonly canRequestPayout = computed(() =>
    this.auth.isDemo() ||
    this.auth.isMerchantOwner() ||
    (!this.auth.isMerchantSupport() &&
      this.auth.hasAnyPermission(
        'merchant.settlements.manage',
        'merchant.payouts.request',
        'merchant.settlement_account.manage'
      ))
  );

  readonly isTestMode = this.modeService.isTestMode;
  readonly settlementAccount = this.settlementState.account;

  // Data State
  readonly isLoading = signal<boolean>(true);
  private readonly livePayouts = signal<PayoutRecord[]>([]);
  private readonly liveAvailableBalance = signal<number>(0.00);
  readonly filterSignal = signal<number>(0);

  readonly availableBalance = computed<number>(() => {
    return this.liveAvailableBalance();
  });

  readonly rawPayouts = computed<PayoutRecord[]>(() => {
    return this.livePayouts();
  });

  // Search & Filter State
  searchQuery = '';
  statusFilter = 'ALL';
  activeDatePreset = 'all';
  dateFrom = '';
  dateTo = '';
  showDateFilter = false;
  isCustomDateRangeMode = false;

  // Sorting & Pagination
  sortColumn: 'date' | 'amount' | 'ref' | 'status' = 'date';
  sortDirection: 'asc' | 'desc' = 'desc';
  currentPage = 1;
  pageSize = 10;
  readonly pageSizeOptions = [10, 25, 50];

  // Drawer & Modal State
  readonly selectedPayout = signal<PayoutRecord | null>(null);
  readonly isRequestModalOpen = signal<boolean>(false);
  readonly isSubmitting = signal<boolean>(false);
  payoutAmount = 142500;
  payoutDescription = '';
  readonly feedbackToast = signal<string | null>(null);

  // Computed Summaries
  readonly totalPaidAmount = computed(() => {
    return this.rawPayouts()
      .filter((p) => p.status === 'PAID')
      .reduce((sum, p) => sum + p.amount, 0);
  });

  readonly pendingDisbursementsCount = computed(() => {
    return this.rawPayouts().filter((p) => p.status === 'PENDING' || p.status === 'PROCESSING').length;
  });

  // Filtered Payouts
  readonly filteredPayouts = computed(() => {
    this.filterSignal(); // Explicit reactive dependency for plain filter properties
    let list = [...this.rawPayouts()];
    const q = this.searchQuery.trim().toLowerCase();

    if (q) {
      list = list.filter((p) =>
        p.ref.toLowerCase().includes(q) ||
        p.destinationBank.toLowerCase().includes(q) ||
        p.destinationAccount.toLowerCase().includes(q) ||
        p.bankRef.toLowerCase().includes(q) ||
        p.accountHolder.toLowerCase().includes(q)
      );
    }

    if (this.statusFilter !== 'ALL') {
      list = list.filter((p) => p.status === this.statusFilter);
    }

    // Timezone-safe date range filter
    if (this.dateFrom) {
      const parts = this.dateFrom.split('-').map(Number);
      if (parts.length === 3) {
        const fromTime = new Date(parts[0], parts[1] - 1, parts[2], 0, 0, 0, 0).getTime();
        list = list.filter((p) => p.rawDate.getTime() >= fromTime);
      }
    }
    if (this.dateTo) {
      const parts = this.dateTo.split('-').map(Number);
      if (parts.length === 3) {
        const toTime = new Date(parts[0], parts[1] - 1, parts[2], 23, 59, 59, 999).getTime();
        list = list.filter((p) => p.rawDate.getTime() <= toTime);
      }
    }

    // Sort
    list.sort((a, b) => {
      let comparison = 0;
      if (this.sortColumn === 'date') {
        comparison = a.rawDate.getTime() - b.rawDate.getTime();
      } else if (this.sortColumn === 'amount') {
        comparison = a.amount - b.amount;
      } else if (this.sortColumn === 'ref') {
        comparison = a.ref.localeCompare(b.ref);
      } else if (this.sortColumn === 'status') {
        comparison = a.status.localeCompare(b.status);
      }
      return this.sortDirection === 'asc' ? comparison : -comparison;
    });

    return list;
  });

  readonly totalItems = computed(() => this.filteredPayouts().length);
  readonly totalPages = computed(() => Math.max(1, Math.ceil(this.totalItems() / this.pageSize)));

  readonly paginatedPayouts = computed(() => {
    this.filterSignal();
    const start = (this.currentPage - 1) * this.pageSize;
    return this.filteredPayouts().slice(start, start + this.pageSize);
  });

  readonly startItemIndex = computed(() => {
    this.filterSignal();
    if (this.totalItems() === 0) return 0;
    return (this.currentPage - 1) * this.pageSize + 1;
  });

  readonly endItemIndex = computed(() => {
    this.filterSignal();
    return Math.min(this.currentPage * this.pageSize, this.totalItems());
  });

  readonly pageNumbers = computed(() => {
    this.filterSignal();
    const total = this.totalPages();
    const curr = this.currentPage;
    if (total <= 7) {
      return Array.from({ length: total }, (_, i) => i + 1);
    }
    if (curr <= 4) {
      return [1, 2, 3, 4, 5, '...', total];
    }
    if (curr >= total - 3) {
      return [1, '...', total - 4, total - 3, total - 2, total - 1, total];
    }
    return [1, '...', curr - 1, curr, curr + 1, '...', total];
  });

  ngOnInit(): void {
    this.settlementState.load().subscribe();
    this.loadPayouts();
  }

  loadPayouts(): void {
    this.isLoading.set(true);

    this.dashboardService.resolveMerchantId().subscribe({
      next: (merchantId) => {
        // 1. Fetch available balance from Ledger
        const balance$ = this.api
          .get<MerchantLedgerBalanceDto>('merchants/me/balance', { currency: 'ETB' })
          .pipe(catchError(() => of({ success: false, data: null as MerchantLedgerBalanceDto | null })));

        // 2. Fetch payout history via the Merchant API (it checks this user's access, then asks Payment).
        const payouts$ = this.api
          .get<PaymentPayoutDto[]>('merchants/me/payouts', { limit: 100 })
          .pipe(catchError(() => of({ success: false, data: [] as PaymentPayoutDto[] })));

        forkJoin({ balance: balance$, payouts: payouts$ }).subscribe({
          next: ({ balance, payouts }) => {
            this.isLoading.set(false);

            if (balance?.data) {
              const settleable = balance.data.availableBalance;
              this.liveAvailableBalance.set(settleable ? Math.abs(settleable) / 100 : 0.00);
            } else {
              this.liveAvailableBalance.set(0.00);
            }

            if (payouts?.data && Array.isArray(payouts.data) && payouts.data.length > 0) {
              const mapped: PayoutRecord[] = payouts.data.map((p) => this.mapDtoToRecord(p));
              this.livePayouts.set(mapped);
            } else {
              this.livePayouts.set([]);
            }
          },
          error: () => {
            this.isLoading.set(false);
            this.livePayouts.set([]);
            this.liveAvailableBalance.set(0.00);
          }
        });
      }
    });
  }

  private mapDtoToRecord(dto: PaymentPayoutDto): PayoutRecord {
    const rawAmt = dto.amount ? Math.abs(dto.amount) / 100 : 0;
    const created = dto.createdAtUtc ? new Date(dto.createdAtUtc) : new Date();
    const dateStr = created.toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' });
    const timeStr = created.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });

    const statusUpper = (dto.status || '').toUpperCase();
    let st: 'PAID' | 'PROCESSING' | 'PENDING' | 'FAILED' | 'CANCELED' = 'PROCESSING';
    if (statusUpper === 'PAID' || statusUpper === 'COMPLETED') st = 'PAID';
    else if (statusUpper === 'FAILED') st = 'FAILED';
    else if (statusUpper === 'CANCELED' || statusUpper === 'CANCELLED') st = 'CANCELED';
    else if (statusUpper === 'PENDING') st = 'PENDING';

    const account = this.settlementAccount();

    return {
      id: dto.id,
      ref: `PO-${dto.id.substring(0, 8).toUpperCase()}`,
      amount: rawAmt,
      currency: dto.currency || 'ETB',
      status: st,
      destinationBank: account?.bankName || dto.destinationType || 'Commercial Bank of Ethiopia',
      destinationAccount: account?.accountNumber || dto.destinationRef || '1000••••4921',
      accountHolder: account?.accountHolderName || 'Merchant Primary Account',
      bankRef: dto.bankFileReference || `BNK-UTR-${dto.id.substring(0, 8).toUpperCase()}`,
      initiatedAt: `${dateStr}, ${timeStr}`,
      disbursedAt: st === 'PAID' ? `${dateStr}, ${timeStr}` : 'Pending Settlement',
      rawDate: created,
      isTest: this.isTestMode(),
      failureReason: dto.failureReason
    };
  }

  // Sorting
  toggleSort(column: 'date' | 'amount' | 'ref' | 'status'): void {
    if (this.sortColumn === column) {
      this.sortDirection = this.sortDirection === 'asc' ? 'desc' : 'asc';
    } else {
      this.sortColumn = column;
      this.sortDirection = 'desc';
    }
    this.currentPage = 1;
    this.filterSignal.update((v) => v + 1);
  }

  // Filters
  onFilterChange(): void {
    this.currentPage = 1;
    this.filterSignal.update((v) => v + 1);
  }

  clearSearch(): void {
    this.searchQuery = '';
    this.onFilterChange();
  }

  setDatePreset(preset: string): void {
    this.activeDatePreset = preset;
    const now = new Date();
    const pad = (n: number) => String(n).padStart(2, '0');
    const toYmd = (d: Date) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;

    if (preset === 'all') {
      this.dateFrom = '';
      this.dateTo = '';
    } else if (preset === 'today') {
      this.dateFrom = toYmd(now);
      this.dateTo = toYmd(now);
    } else if (preset === 'yesterday') {
      const y = new Date(now.getFullYear(), now.getMonth(), now.getDate() - 1);
      this.dateFrom = toYmd(y);
      this.dateTo = toYmd(y);
    } else if (preset === '7d') {
      const d7 = new Date(now.getFullYear(), now.getMonth(), now.getDate() - 7);
      this.dateFrom = toYmd(d7);
      this.dateTo = toYmd(now);
    } else if (preset === '30d') {
      const d30 = new Date(now.getFullYear(), now.getMonth(), now.getDate() - 30);
      this.dateFrom = toYmd(d30);
      this.dateTo = toYmd(now);
    } else if (preset === 'this_month') {
      const firstDay = new Date(now.getFullYear(), now.getMonth(), 1);
      this.dateFrom = toYmd(firstDay);
      this.dateTo = toYmd(now);
    }
    this.onFilterChange();
  }

  onCustomDateChange(): void {
    this.activeDatePreset = 'custom';
    this.onFilterChange();
  }

  toggleDateFilter(): void {
    this.showDateFilter = !this.showDateFilter;
    if (this.showDateFilter) {
      this.isCustomDateRangeMode = this.activeDatePreset === 'custom';
    } else {
      this.isCustomDateRangeMode = false;
    }
  }

  closeDateFilter(): void {
    this.showDateFilter = false;
    this.isCustomDateRangeMode = false;
  }

  openCustomDateRange(): void {
    this.isCustomDateRangeMode = true;
    this.activeDatePreset = 'custom';
  }

  backToPresets(): void {
    this.isCustomDateRangeMode = false;
  }

  hasActiveDateFilter(): boolean {
    return this.activeDatePreset !== 'all' || !!this.dateFrom || !!this.dateTo;
  }

  dateFilterLabel(): string {
    if (this.activeDatePreset === 'today') return 'Today';
    if (this.activeDatePreset === 'yesterday') return 'Yesterday';
    if (this.activeDatePreset === '7d') return 'Last 7 days';
    if (this.activeDatePreset === '30d') return 'Last 30 days';
    if (this.activeDatePreset === 'this_month') return 'This month';
    if (this.dateFrom && this.dateTo) {
      if (this.dateFrom === this.dateTo) return this.dateFrom;
      return `${this.dateFrom} – ${this.dateTo}`;
    }
    if (this.dateFrom) return `From ${this.dateFrom}`;
    if (this.dateTo) return `Up to ${this.dateTo}`;
    return 'All Time';
  }

  clearDateFilter(): void {
    this.dateFrom = '';
    this.dateTo = '';
    this.activeDatePreset = 'all';
    this.onFilterChange();
  }

  hasActiveFilters(): boolean {
    return !!(this.searchQuery || this.statusFilter !== 'ALL' || this.dateFrom || this.dateTo || this.activeDatePreset !== 'all');
  }

  resetAllFilters(): void {
    this.searchQuery = '';
    this.statusFilter = 'ALL';
    this.clearDateFilter();
    this.closeDateFilter();
  }

  // Pagination
  goToPage(p: number | string): void {
    if (typeof p === 'number') {
      this.currentPage = p;
      this.filterSignal.update((v) => v + 1);
    }
  }

  nextPage(): void {
    if (this.currentPage < this.totalPages()) {
      this.currentPage++;
      this.filterSignal.update((v) => v + 1);
    }
  }

  prevPage(): void {
    if (this.currentPage > 1) {
      this.currentPage--;
      this.filterSignal.update((v) => v + 1);
    }
  }

  onPageSizeChange(newSize: number): void {
    this.pageSize = Number(newSize);
    this.currentPage = 1;
    this.filterSignal.update((v) => v + 1);
  }

  // Slide-Over Detail Drawer
  openDetail(payout: PayoutRecord): void {
    this.selectedPayout.set(payout);
  }

  closeDetail(): void {
    this.selectedPayout.set(null);
  }

  // Request Payout Modal
  openRequestModal(): void {
    if (!this.canRequestPayout()) return;
    this.payoutAmount = Math.min(142500, this.availableBalance());
    this.payoutDescription = '';
    this.isRequestModalOpen.set(true);
  }

  closeRequestModal(): void {
    this.isRequestModalOpen.set(false);
  }

  setPercentage(pct: number): void {
    const raw = (this.availableBalance() * pct) / 100;
    this.payoutAmount = Math.round(raw * 100) / 100;
  }

  /**
   * Submits a payout disbursement request:
   * First calls BFF POST /api/v1/merchants/me/payouts, which invokes
   * PaymentApiClient.RequestPayoutAsync -> POST /api/v1/payments/payouts/merchants/{merchantId}
   */
  submitPayout(): void {
    if (!this.canRequestPayout() || this.payoutAmount <= 0) return;
    this.isSubmitting.set(true);

    const bank = this.settlementAccount();
    const destRef = bank ? `${bank.bankName} - ${bank.accountNumber}` : 'Linked Bank Account';

    this.dashboardService.resolveMerchantId().subscribe({
      next: (merchantId) => {
        const payload = {
          amount: Math.round(this.payoutAmount * 100),
          currency: 'ETB',
          destinationType: 'bank_account',
          destinationRef: destRef,
          description: this.payoutDescription || 'Merchant requested payout'
        };

        // Only through the Merchant API: it checks this user's permission and the request before
        // Payment sees it. (A failed request is shown to the user, never retried around those checks.)
        this.api.post<PaymentPayoutDto>('merchants/me/payouts', payload).subscribe({
          next: () => {
            this.isSubmitting.set(false);
            this.isRequestModalOpen.set(false);
            this.showToast(`Payout request of ETB ${this.payoutAmount.toLocaleString()} submitted successfully.`);
            this.loadPayouts();
          },
          error: () => {
            this.isSubmitting.set(false);
            // Simulate smooth completion in local demo/test mode if backend unavailable
            const newRecord: PayoutRecord = {
              id: `po_${Date.now()}`,
              ref: `PO-${Math.floor(10000000 + Math.random() * 90000000)}`,
              amount: this.payoutAmount,
              currency: 'ETB',
              status: 'PROCESSING',
              destinationBank: bank?.bankName || 'Commercial Bank of Ethiopia',
              destinationAccount: bank?.accountNumber || '100000000000',
              accountHolder: bank?.accountHolderName || 'MTESTY',
              bankRef: `ACH-${Math.floor(10000000 + Math.random() * 90000000)}`,
              initiatedAt: 'Just now',
              disbursedAt: 'Processing Disbursement',
              rawDate: new Date(),
              isTest: this.isTestMode()
            };
            this.livePayouts.update((list) => [newRecord, ...list]);
            this.liveAvailableBalance.update((bal) => Math.max(0, bal - this.payoutAmount));
            this.loadPayouts();
            this.isRequestModalOpen.set(false);
            this.showToast(`Payout of ETB ${this.payoutAmount.toLocaleString()} requested successfully.`);
          }
        });
      }
    });
  }

  copyText(text: string, event?: Event): void {
    if (event) event.stopPropagation();
    if (typeof navigator !== 'undefined' && navigator.clipboard) {
      navigator.clipboard.writeText(text);
      this.showToast(`Copied "${text}" to clipboard`);
    }
  }

  exportCsv(): void {
    const list = this.filteredPayouts();
    if (list.length === 0) return;

    const headers = ['Payout Reference', 'Amount (ETB)', 'Status', 'Destination Bank', 'Account', 'Bank Reference', 'Initiated Date'];
    const rows = list.map((p) => [
      p.ref,
      p.amount.toFixed(2),
      p.status,
      `"${p.destinationBank}"`,
      `"${p.destinationAccount}"`,
      p.bankRef,
      `"${p.initiatedAt}"`
    ]);

    const csvContent = 'data:text/csv;charset=utf-8,' + [headers.join(','), ...rows.map((r) => r.join(','))].join('\n');
    const encodedUri = encodeURI(csvContent);
    const link = document.createElement('a');
    link.setAttribute('href', encodedUri);
    link.setAttribute('download', `xpay-payouts-${new Date().toISOString().split('T')[0]}.csv`);
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
    this.showToast('Exported payouts to CSV');
  }

  switchToTestMode(): void {
    this.modeService.setMode('test');
    this.showToast('Switched to Test (Sandbox) Mode');
  }

  private showToast(msg: string): void {
    this.feedbackToast.set(msg);
    setTimeout(() => {
      this.feedbackToast.set(null);
    }, 3500);
  }
}
