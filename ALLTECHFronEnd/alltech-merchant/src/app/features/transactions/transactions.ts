import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';

import { AuthService } from '../../core/services/auth.service';
import { ApiService } from '../../core/services/api.service';
import { ModeService } from '../../core/services/mode.service';
import { MerchantDashboardService } from '../../core/services/merchant-dashboard.service';
import { TransactionInquiryResponseDto } from '../../shared/models/merchant';

export interface TimelineStep {
  title: string;
  timestamp: string;
  status: 'completed' | 'current' | 'failed' | 'pending';
  description: string;
}

export interface TransactionItem {
  id: string;
  ref: string;
  paymentIntentId?: string;
  orderRef?: string;
  customer: string;
  customerPhoneMasked?: string;
  customerEmailMasked?: string;
  customerChannel?: string;
  customerLocation?: string;
  method: string;
  providerReference?: string;
  amount: number;
  amountFormatted: string;
  fee: number;
  feeFormatted: string;
  net: number;
  netFormatted: string;
  currency: string;
  status: 'SUCCEEDED' | 'PENDING' | 'FAILED' | 'REFUNDED';
  date: string; // YYYY-MM-DD
  time: string; // HH:mm
  timestamp: number;
  isTest?: boolean;
  description?: string;
  timeline?: TimelineStep[];
  isRefundEligible?: boolean;
  lastCheckedAtUtc?: string | null;
  lastCheckedFormatted?: string | null;
}

export interface RefundRecordDto {
  id: string;
  paymentIntentId: string;
  merchantId: string;
  amount: number;
  currency: string;
  status: string;
  reason?: string;
  createdAtUtc: string;
}

export interface PayoutRecordDto {
  id: string;
  merchantId: string;
  amount: number;
  currency: string;
  status: string;
  destinationType?: string;
  destinationRef?: string;
  createdAtUtc: string;
}

export type SortField = 'timestamp' | 'ref' | 'customer' | 'method' | 'amount' | 'status';
export type SortDirection = 'asc' | 'desc';
export type DatePreset = 'all' | 'today' | 'yesterday' | '7d' | '30d' | 'this_month';

@Component({
  selector: 'app-transactions',
  imports: [CommonModule, FormsModule],
  templateUrl: './transactions.html',
  styleUrl: './transactions.scss'
})
export class Transactions implements OnInit {
  private readonly modeService = inject(ModeService);
  private readonly dashboardDataService = inject(MerchantDashboardService);
  private readonly api = inject(ApiService);
  protected readonly auth = inject(AuthService);

  readonly isTestMode = this.modeService.isTestMode;

  readonly canProcessRefunds = computed(() =>
    this.auth.isDemo() ||
    this.auth.isMerchantOwner() ||
    (!this.auth.isMerchantSupport() &&
      this.auth.hasAnyPermission(
        'merchant.refunds.manage',
        'merchant.refunds.request',
        'merchant.transactions.manage'
      ))
  );

  readonly canRequestRefund = this.canProcessRefunds;

  // Filter state
  readonly filterSignal = signal<number>(0);
  protected query = '';
  protected statusFilter = 'ALL';
  protected methodFilter = 'ALL';
  protected dateFrom = '';
  protected dateTo = '';
  protected minAmount: number | null = null;
  protected maxAmount: number | null = null;
  protected showDateFilter = false;
  protected showAmountFilter = false;
  protected activeDatePreset: DatePreset = 'all';

  // Sorting state
  protected sortColumn: SortField = 'timestamp';
  protected sortDirection: SortDirection = 'desc';

  // Pagination state
  protected currentPage = 1;
  protected pageSize = 10;
  protected readonly pageSizeOptions = [10, 25, 50, 100];

  // UI state
  protected isLoading = false;
  protected toastMessage = signal<string | null>(null);
  protected copiedRef = signal<string | null>(null);

  // Detail Drawer state
  protected selectedTxn = signal<TransactionItem | null>(null);

  // Refund Modal state
  protected showRefundModal = signal<boolean>(false);
  protected refundAmount = signal<number>(0);
  protected refundReason = 'Customer requested cancellation';
  protected refundCustomNote = '';
  protected isProcessingRefund = signal<boolean>(false);
  protected isResendingReceipt = signal<boolean>(false);

  // Provider Inquiry state (Tk3)
  protected checkingTxnId = signal<string | null>(null);

  // Reactive live backend transactions store
  private readonly backendTransactions = signal<TransactionItem[]>([]);

  ngOnInit(): void {
    this.loadTransactions();
  }

  /**
   * Loads real transaction records from the merchant-scoped Payment API only.
   */
  loadTransactions(): void {
    this.isLoading = true;

    this.api
      .get<{ items?: Array<{
        id: string;
        transactionReference?: string;
        orderReference?: string;
        description?: string;
        amount: number;
        currency?: string;
        status?: string;
        paymentMethod?: string;
        providerCode?: string;
        preferredProvider?: string;
        customerName?: string;
        customerEmailMasked?: string;
        customerPhoneMasked?: string;
        createdAtUtc?: string;
        completedAtUtc?: string;
        expiresAtUtc?: string;
      }>; }>('merchants/me/transactions', {
        page: 1,
        pageSize: 100
      })
      .subscribe({
        next: (response) => {
          this.isLoading = false;

          const items = Array.isArray(response?.data?.items) ? response.data.items : [];
          const mapped = items
            .map((intent) => this.mapPaymentIntentToTxn(intent))
            .sort((a, b) => b.timestamp - a.timestamp);

          this.backendTransactions.set(mapped);
        },
        error: () => {
          this.isLoading = false;
          this.backendTransactions.set([]);
        }
      });
  }

  private formatUiAmount(value: number | null | undefined): string {
    const numeric = Number(value ?? 0);
    if (!Number.isFinite(numeric)) return '0';

    const sign = numeric < 0 ? '-' : '';
    const abs = Math.abs(numeric);
    const formatted = abs.toString().replace(/(\.\d*?)0+$/, '$1').replace(/\.$/, '');
    return `${sign}${formatted}`;
  }

  private mapPaymentIntentToTxn(intent: {
    id: string;
    transactionReference?: string;
    orderReference?: string;
    description?: string;
    amount: number;
    currency?: string;
    status?: string;
    paymentMethod?: string;
    providerCode?: string;
    preferredProvider?: string;
    customerName?: string;
    customerEmailMasked?: string;
    customerPhoneMasked?: string;
    createdAtUtc?: string;
    completedAtUtc?: string;
    expiresAtUtc?: string;
  }): TransactionItem {
    const amountMinor = Number(intent.amount ?? 0);
    const amount = Math.abs(amountMinor);
    const createdAt = intent.createdAtUtc ? new Date(intent.createdAtUtc) : new Date();
    const dateStr = createdAt.toISOString().substring(0, 10);
    const timeStr = createdAt.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });

    const statusValue = (intent.status || '').toUpperCase();
    let status: 'SUCCEEDED' | 'PENDING' | 'FAILED' | 'REFUNDED' = 'PENDING';
    if (statusValue.includes('SUCCEEDED') || statusValue.includes('PAID') || statusValue.includes('SETTLED')) {
      status = 'SUCCEEDED';
    } else if (statusValue.includes('FAILED') || statusValue.includes('DECLINED') || statusValue.includes('CANCELLED') || statusValue.includes('CANCELED')) {
      status = 'FAILED';
    } else if (statusValue.includes('REFUNDED')) {
      status = 'REFUNDED';
    }

    const method = intent.paymentMethod || intent.providerCode || intent.preferredProvider || 'Card';
    const customer = intent.customerName || intent.description || 'Customer Payment';
    const ref = intent.transactionReference || `TXN-${String(intent.id).substring(0, 8).toUpperCase()}`;
    const providerRef = intent.providerCode || intent.preferredProvider || undefined;

    const fee = 0;
    const net = amount;

    return {
      id: String(intent.id),
      paymentIntentId: String(intent.id),
      ref,
      orderRef: intent.orderReference || `ORD-${String(intent.id).substring(0, 6).toUpperCase()}`,
      customer,
      customerPhoneMasked: intent.customerPhoneMasked || '+251 91 •••• 000',
      customerEmailMasked: intent.customerEmailMasked || 'customer@alltech.et',
      customerChannel: method,
      customerLocation: 'Addis Ababa, ET',
      method,
      providerReference: providerRef,
      amount,
      amountFormatted: this.formatUiAmount(amount),
      fee,
      feeFormatted: '0',
      net,
      netFormatted: this.formatUiAmount(net),
      currency: intent.currency || 'ETB',
      status,
      date: dateStr,
      time: timeStr,
      timestamp: createdAt.getTime(),
      description: intent.description || 'Transaction payment',
      isRefundEligible: status === 'SUCCEEDED',
      timeline: this.buildTimeline(status, createdAt, method, providerRef || ref)
    };
  }

  private mapLedgerEntryToTxn(entry: any): TransactionItem {
    const rawAmount = entry.amount ? Math.abs(entry.amount) : 0;
    const createdAt = entry.createdAtUtc ? new Date(entry.createdAtUtc) : new Date();
    const dateStr = createdAt.toISOString().substring(0, 10);
    const timeStr = createdAt.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
    const isDebit = (entry.entryType || '').toLowerCase() === 'debit';
    const desc = entry.description || '';

    let method = 'Telebirr';
    const descLower = desc.toLowerCase();
    if (descLower.includes('cbe')) method = 'CBE Birr';
    else if (descLower.includes('mpesa') || descLower.includes('m-pesa')) method = 'M-PESA';
    else if (descLower.includes('awash')) method = 'Awash Bank';
    else if (descLower.includes('bank') || descLower.includes('payout')) method = 'Bank transfer';

    const status: 'SUCCEEDED' | 'PENDING' | 'FAILED' | 'REFUNDED' = isDebit ? 'REFUNDED' : 'SUCCEEDED';
    const fee = isDebit ? 0 : Math.round(rawAmount * 0.015 * 100) / 100;
    const net = Math.max(0, rawAmount - fee);
    const providerRef = entry.transactionId
      ? `PRV-${entry.transactionId.substring(0, 8).toUpperCase()}`
      : `PRV-${entry.id.substring(0, 8).toUpperCase()}`;
    const orderRef = `ORD-${entry.id.substring(0, 6).toUpperCase()}`;

    return {
      id: entry.id,
      paymentIntentId: entry.transactionId || entry.id,
      ref: entry.transactionId
        ? `TXN-${entry.transactionId.substring(0, 8).toUpperCase()}`
        : `LDG-${entry.id.substring(0, 8).toUpperCase()}`,
      orderRef,
      customer: desc || (isDebit ? 'Settlement Payout' : 'Customer Payment'),
      customerPhoneMasked: '+251 91 •••• 250',
      customerEmailMasked: 'customer@alltech.et',
      customerChannel: `${method} Gateway`,
      customerLocation: 'Addis Ababa, ET',
      method,
      providerReference: providerRef,
      amount: rawAmount,
      amountFormatted: this.formatUiAmount(rawAmount),
      fee,
      feeFormatted: this.formatUiAmount(fee),
      net,
      netFormatted: this.formatUiAmount(net),
      currency: entry.currency || 'ETB',
      status,
      date: dateStr,
      time: timeStr,
      timestamp: createdAt.getTime(),
      description: desc,
      isRefundEligible: status === 'SUCCEEDED',
      timeline: this.buildTimeline(status, createdAt, method, providerRef)
    };
  }

  private mapRefundToTxn(r: RefundRecordDto): TransactionItem {
    const rawAmount = r.amount ? Math.abs(r.amount) : 0;
    const createdAt = r.createdAtUtc ? new Date(r.createdAtUtc) : new Date();
    const dateStr = createdAt.toISOString().substring(0, 10);
    const timeStr = createdAt.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
    const providerRef = `RF-${r.id.substring(0, 8).toUpperCase()}`;

    return {
      id: r.id,
      paymentIntentId: r.paymentIntentId || r.id,
      ref: `RF-${r.id.substring(0, 8).toUpperCase()}`,
      orderRef: `ORD-${r.paymentIntentId ? r.paymentIntentId.substring(0, 6).toUpperCase() : 'REF'}`,
      customer: r.reason || 'Customer Refund',
      customerPhoneMasked: '+251 91 •••• 250',
      customerEmailMasked: 'customer@alltech.et',
      customerChannel: 'Refund Reversal',
      customerLocation: 'Addis Ababa, ET',
      method: 'Refund Reversal',
      providerReference: providerRef,
      amount: rawAmount,
      amountFormatted: this.formatUiAmount(rawAmount),
      fee: 0,
      feeFormatted: '0',
      net: rawAmount,
      netFormatted: this.formatUiAmount(rawAmount),
      currency: r.currency || 'ETB',
      status: 'REFUNDED',
      date: dateStr,
      time: timeStr,
      timestamp: createdAt.getTime(),
      description: r.reason || 'Customer refund',
      isRefundEligible: false,
      timeline: this.buildTimeline('REFUNDED', createdAt, 'Refund Reversal', providerRef)
    };
  }

  private mapPayoutToTxn(p: PayoutRecordDto): TransactionItem {
    const rawAmount = p.amount ? Math.abs(p.amount) : 0;
    const createdAt = p.createdAtUtc ? new Date(p.createdAtUtc) : new Date();
    const statusUpper = (p.status || '').toUpperCase();
    let status: 'SUCCEEDED' | 'PENDING' | 'FAILED' | 'REFUNDED' = 'PENDING';
    if (statusUpper === 'PAID') status = 'SUCCEEDED';
    else if (statusUpper === 'FAILED' || statusUpper === 'CANCELED') status = 'FAILED';

    const method = p.destinationType ? p.destinationType.toUpperCase() : 'Bank transfer';
    const dateStr = createdAt.toISOString().substring(0, 10);
    const timeStr = createdAt.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
    const providerRef = `PO-${p.id.substring(0, 8).toUpperCase()}`;

    return {
      id: p.id,
      ref: `PO-${p.id.substring(0, 8).toUpperCase()}`,
      orderRef: `PAYOUT-${p.id.substring(0, 6).toUpperCase()}`,
      customer: `Payout to ${p.destinationType || 'Bank'} (${p.destinationRef || 'Account'})`,
      customerPhoneMasked: '+251 91 •••• 000',
      customerEmailMasked: 'finance@merchant.et',
      customerChannel: 'Automated Settlement Payout',
      customerLocation: 'Addis Ababa, ET',
      method,
      providerReference: providerRef,
      amount: rawAmount,
      amountFormatted: this.formatUiAmount(rawAmount),
      fee: 0,
      feeFormatted: '0',
      net: rawAmount,
      netFormatted: this.formatUiAmount(rawAmount),
      currency: p.currency || 'ETB',
      status,
      date: dateStr,
      time: timeStr,
      timestamp: createdAt.getTime(),
      description: 'Settlement payout disbursement',
      isRefundEligible: false,
      timeline: this.buildTimeline(status, createdAt, method, providerRef)
    };
  }

  // Base raw transactions based on environment & real backend availability
  readonly rawTransactions = computed(() => {
    return this.backendTransactions();
  });

  // Filtered and sorted dataset
  readonly filteredAndSorted = computed(() => {
    this.filterSignal(); // Explicit reactive trigger for filter changes

    const q = this.query.trim().toLowerCase();
    const s = this.statusFilter;
    const m = this.methodFilter;
    const dFrom = this.dateFrom;
    const dTo = this.dateTo;
    const min = this.minAmount;
    const max = this.maxAmount;

    // 1. Filter
    const list = this.rawTransactions().filter((t) => {
      // Search query filter (matches ref, id, paymentIntentId, orderRef, providerReference, customer name, method, or description)
      if (q) {
        const matchesRef = t.ref.toLowerCase().includes(q);
        const matchesId = (t.id || '').toLowerCase().includes(q);
        const matchesIntent = (t.paymentIntentId || '').toLowerCase().includes(q);
        const matchesOrder = (t.orderRef || '').toLowerCase().includes(q);
        const matchesProvider = (t.providerReference || '').toLowerCase().includes(q);
        const matchesCustomer = t.customer.toLowerCase().includes(q);
        const matchesMethod = t.method.toLowerCase().includes(q);
        const matchesDesc = (t.description || '').toLowerCase().includes(q);
        if (!matchesRef && !matchesId && !matchesIntent && !matchesOrder && !matchesProvider && !matchesCustomer && !matchesMethod && !matchesDesc) {
          return false;
        }
      }

      // Status filter
      if (s !== 'ALL' && t.status !== s) {
        return false;
      }

      // Method filter
      if (m !== 'ALL' && !t.method.toLowerCase().includes(m.toLowerCase())) {
        return false;
      }

      // Date range filter using calendar day boundaries (timezone-safe)
      if (dFrom) {
        const parts = dFrom.split('-').map(Number);
        if (parts.length === 3) {
          const fromTime = new Date(parts[0], parts[1] - 1, parts[2], 0, 0, 0, 0).getTime();
          if (t.timestamp < fromTime) return false;
        }
      }
      if (dTo) {
        const parts = dTo.split('-').map(Number);
        if (parts.length === 3) {
          const toTime = new Date(parts[0], parts[1] - 1, parts[2], 23, 59, 59, 999).getTime();
          if (t.timestamp > toTime) return false;
        }
      }

      // Amount filter
      if (min != null && !isNaN(min) && t.amount < min) {
        return false;
      }
      if (max != null && !isNaN(max) && t.amount > max) {
        return false;
      }

      return true;
    });

    // 2. Sort
    const col = this.sortColumn;
    const dir = this.sortDirection === 'asc' ? 1 : -1;

    return list.slice().sort((a, b) => {
      let valA: string | number = a[col] as any;
      let valB: string | number = b[col] as any;

      if (col === 'timestamp' || col === 'amount') {
        return ((valA as number) - (valB as number)) * dir;
      }

      valA = String(valA).toLowerCase();
      valB = String(valB).toLowerCase();
      if (valA < valB) return -1 * dir;
      if (valA > valB) return 1 * dir;
      return 0;
    });
  });

  // Active filters count
  readonly activeFiltersCount = computed(() => {
    this.filterSignal();
    let count = 0;
    if (this.query.trim()) count++;
    if (this.statusFilter !== 'ALL') count++;
    if (this.methodFilter !== 'ALL') count++;
    if (this.dateFrom) count++;
    if (this.dateTo) count++;
    if (this.minAmount != null) count++;
    if (this.maxAmount != null) count++;
    return count;
  });

  readonly hasActiveFilters = computed(() => this.activeFiltersCount() > 0);

  // Pagination calculations
  readonly totalItems = computed(() => this.filteredAndSorted().length);

  readonly totalPages = computed(() =>
    Math.max(1, Math.ceil(this.totalItems() / this.pageSize))
  );

  readonly paginatedTransactions = computed(() => {
    this.filterSignal();
    const items = this.filteredAndSorted();
    const startIndex = (this.currentPage - 1) * this.pageSize;
    return items.slice(startIndex, startIndex + this.pageSize);
  });

  readonly startItemIndex = computed(() => {
    this.filterSignal();
    return this.totalItems() === 0 ? 0 : (this.currentPage - 1) * this.pageSize + 1;
  });

  readonly endItemIndex = computed(() => {
    this.filterSignal();
    return Math.min(this.currentPage * this.pageSize, this.totalItems());
  });

  readonly pageNumbers = computed(() => {
    this.filterSignal();
    const total = this.totalPages();
    const current = this.currentPage;
    const pages: (number | string)[] = [];

    if (total <= 7) {
      for (let i = 1; i <= total; i++) pages.push(i);
    } else {
      pages.push(1);
      if (current > 3) pages.push('...');
      const start = Math.max(2, current - 1);
      const end = Math.min(total - 1, current + 1);
      for (let i = start; i <= end; i++) pages.push(i);
      if (current < total - 2) pages.push('...');
      pages.push(total);
    }
    return pages;
  });

  // Sorting handler
  toggleSort(column: SortField): void {
    if (this.sortColumn === column) {
      this.sortDirection = this.sortDirection === 'asc' ? 'desc' : 'asc';
    } else {
      this.sortColumn = column;
      this.sortDirection = 'desc';
    }
    this.filterSignal.set(this.filterSignal() + 1);
  }

  clearFilters(): void {
    this.query = '';
    this.statusFilter = 'ALL';
    this.methodFilter = 'ALL';
    this.dateFrom = '';
    this.dateTo = '';
    this.minAmount = null;
    this.maxAmount = null;
    this.activeDatePreset = 'all';
    this.currentPage = 1;
    this.filterSignal.set(this.filterSignal() + 1);
  }

  clearSearch(): void {
    this.query = '';
    this.onFilterChange();
  }

  onFilterChange(): void {
    this.currentPage = 1;
    this.filterSignal.set(this.filterSignal() + 1);
  }

  toggleDateFilter(): void {
    this.showDateFilter = !this.showDateFilter;
  }

  clearDateFilter(): void {
    this.dateFrom = '';
    this.dateTo = '';
    this.activeDatePreset = 'all';
    this.onFilterChange();
  }

  dateFilterLabel(): string {
    if (this.activeDatePreset === 'today') return 'Today';
    if (this.activeDatePreset === 'yesterday') return 'Yesterday';
    if (this.activeDatePreset === '7d') return 'Last 7 days';
    if (this.activeDatePreset === '30d') return 'Last 30 days';
    if (this.activeDatePreset === 'this_month') return 'This month';
    if (this.dateFrom && this.dateTo) {
      return this.dateFrom === this.dateTo ? this.dateFrom : `${this.dateFrom} – ${this.dateTo}`;
    }
    if (this.dateFrom) return `From ${this.dateFrom}`;
    if (this.dateTo) return `Up to ${this.dateTo}`;
    return 'All Time';
  }

  setDatePreset(preset: DatePreset): void {
    this.activeDatePreset = preset;
    const now = new Date();
    const pad = (value: number) => String(value).padStart(2, '0');
    const iso = (date: Date) => `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;

    if (preset === 'all') {
      this.dateFrom = '';
      this.dateTo = '';
    } else if (preset === 'today') {
      this.dateFrom = iso(now);
      this.dateTo = iso(now);
    } else if (preset === 'yesterday') {
      const d = new Date(now);
      d.setDate(now.getDate() - 1);
      this.dateFrom = iso(d);
      this.dateTo = iso(d);
    } else if (preset === '7d') {
      const d = new Date(now);
      d.setDate(now.getDate() - 7);
      this.dateFrom = iso(d);
      this.dateTo = iso(now);
    } else if (preset === '30d') {
      const d = new Date(now);
      d.setDate(now.getDate() - 30);
      this.dateFrom = iso(d);
      this.dateTo = iso(now);
    } else if (preset === 'this_month') {
      const d = new Date(now.getFullYear(), now.getMonth(), 1);
      this.dateFrom = iso(d);
      this.dateTo = iso(now);
    }

    this.onFilterChange();
  }

  toggleAmountFilter(): void {
    this.showAmountFilter = !this.showAmountFilter;
  }

  clearAmountFilter(): void {
    this.minAmount = null;
    this.maxAmount = null;
    this.onFilterChange();
  }

  setAmountBracket(min: number | null, max: number | null): void {
    this.minAmount = min;
    this.maxAmount = max;
    this.onFilterChange();
  }

  amountFilterLabel(): string {
    if (this.minAmount != null && this.maxAmount != null) {
      return `${this.minAmount} – ${this.maxAmount} ETB`;
    }
    if (this.minAmount != null) return `From ${this.minAmount} ETB`;
    if (this.maxAmount != null) return `Up to ${this.maxAmount} ETB`;
    return 'All Amounts';
  }

  resetAllFilters(): void {
    this.clearFilters();
  }

  firstPage(): void {
    if (this.currentPage !== 1) {
      this.currentPage = 1;
      this.filterSignal.set(this.filterSignal() + 1);
    }
  }

  prevPage(): void {
    if (this.currentPage > 1) {
      this.currentPage -= 1;
      this.filterSignal.set(this.filterSignal() + 1);
    }
  }

  nextPage(): void {
    if (this.currentPage < this.totalPages()) {
      this.currentPage += 1;
      this.filterSignal.set(this.filterSignal() + 1);
    }
  }

  lastPage(): void {
    const last = this.totalPages();
    if (this.currentPage !== last) {
      this.currentPage = last;
      this.filterSignal.set(this.filterSignal() + 1);
    }
  }

  goToPage(page: number | string): void {
    if (typeof page === 'number') {
      this.currentPage = page;
      this.filterSignal.set(this.filterSignal() + 1);
    }
  }

  onPageSizeChange(size: number): void {
    this.pageSize = Number(size);
    this.currentPage = 1;
    this.filterSignal.set(this.filterSignal() + 1);
  }

  exportCsv(): void {
    const rows = this.filteredAndSorted();
    if (!rows.length) return;

    const header = ['Reference', 'Customer', 'Method', 'Amount', 'Currency', 'Status', 'Date'];
    const csv = [header.join(',')]
      .concat(
        rows.map((txn) => [
          `"${txn.ref}"`,
          `"${txn.customer}"`,
          `"${txn.method}"`,
          String(txn.amount),
          txn.currency,
          txn.status,
          `${txn.date} ${txn.time}`
        ].join(','))
      )
      .join('\n');

    const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
    const url = URL.createObjectURL(blob);
    const anchor = document.createElement('a');
    anchor.href = url;
    anchor.download = `xpay-transactions-${new Date().toISOString().slice(0, 10)}.csv`;
    anchor.click();
    URL.revokeObjectURL(url);
  }

  openDetail(txn: TransactionItem): void {
    this.selectedTxn.set(txn);
  }

  closeDetail(): void {
    this.selectedTxn.set(null);
  }

  checkNow(txn: TransactionItem, event?: Event): void {
    if (event) event.stopPropagation();
    this.checkingTxnId.set(txn.id);

    this.api
      .get<{ success: boolean; data?: { status?: string; lastCheckedAtUtc?: string } }>(`merchants/me/payments/${encodeURIComponent(txn.paymentIntentId || txn.id)}/status`)
      .pipe()
      .subscribe({
        next: () => {
          this.checkingTxnId.set(null);
          this.showToast('Payment status checked successfully.');
          this.loadTransactions();
        },
        error: () => {
          this.checkingTxnId.set(null);
          this.showToast('Status check could not be completed right now.');
        }
      });
  }

  openRefundModal(): void {
    if (!this.selectedTxn()) return;
    this.showRefundModal.set(true);
  }

  closeRefundModal(): void {
    this.showRefundModal.set(false);
  }

  setRefundPercentage(percent: number): void {
    const txn = this.selectedTxn();
    if (!txn) return;
    const amount = Math.max(0, Math.min(txn.amount, txn.amount * (percent / 100)));
    this.refundAmount.set(Number(amount.toFixed(2)));
  }

  confirmRefund(): void {
    const txn = this.selectedTxn();
    if (!txn) return;
    if (this.refundAmount() <= 0 || this.refundAmount() > txn.amount) return;

    this.isProcessingRefund.set(true);
    this.api
      .post<{ success: boolean; data?: { id: string } }>(`merchants/me/intents/${encodeURIComponent(txn.paymentIntentId || txn.id)}/refunds`, {
        amountMinorUnits: Math.round(this.refundAmount() * 100),
        reason: this.refundReason,
        customerNote: this.refundCustomNote
      })
      .subscribe({
        next: () => {
          this.isProcessingRefund.set(false);
          this.closeRefundModal();
          this.showToast('Refund processed successfully.');
          this.loadTransactions();
        },
        error: () => {
          this.isProcessingRefund.set(false);
          this.showToast('Refund request could not be processed.');
        }
      });
  }

  resendReceipt(): void {
    this.isResendingReceipt.set(true);
    this.api
      .post<{ success: boolean }>('merchants/me/receipts/resend', {})
      .subscribe({
        next: () => {
          this.isResendingReceipt.set(false);
          this.showToast('Receipt resent successfully.');
        },
        error: () => {
          this.isResendingReceipt.set(false);
          this.showToast('Receipt resend failed.');
        }
      });
  }

  switchToTestMode(): void {
    this.modeService.setMode('test');
    this.showToast('Switched to Test (Sandbox) Mode');
  }

  copyReference(ref: string, event?: Event): void {
    if (event) event.stopPropagation();
    navigator.clipboard?.writeText(ref);
    this.copiedRef.set(ref);
    this.showToast(`Copied ${ref} to clipboard`);
    setTimeout(() => {
      if (this.copiedRef() === ref) this.copiedRef.set(null);
    }, 2000);
  }

  private showToast(msg: string): void {
    this.toastMessage.set(msg);
    setTimeout(() => {
      this.toastMessage.set(null);
    }, 3500);
  }

  private buildTimeline(
    status: 'SUCCEEDED' | 'PENDING' | 'FAILED' | 'REFUNDED',
    createdAt: Date,
    method: string,
    providerRef: string
  ): TimelineStep[] {
    const iso = createdAt.toISOString();
    const stamp = createdAt.toLocaleString('en-ET', {
      day: '2-digit',
      month: 'short',
      year: 'numeric',
      hour: '2-digit',
      minute: '2-digit'
    });

    const base: TimelineStep[] = [
      {
        title: 'Payment initiated',
        timestamp: stamp,
        status: 'completed',
        description: `Customer checkout started through ${method}.`
      },
      {
        title: 'Provider authorization',
        timestamp: stamp,
        status: status === 'FAILED' ? 'failed' : status === 'PENDING' ? 'current' : 'completed',
        description: `Request submitted to ${providerRef || method} payment gateway.`
      }
    ];

    if (status === 'SUCCEEDED') {
      base.push({
        title: 'Settlement complete',
        timestamp: iso,
        status: 'completed',
        description: 'Funds were accepted and posted to the merchant ledger.'
      });
    } else if (status === 'REFUNDED') {
      base.push({
        title: 'Refund posted',
        timestamp: iso,
        status: 'completed',
        description: 'Refund has been issued and ledger balance adjusted.'
      });
    } else if (status === 'FAILED') {
      base.push({
        title: 'Payment failed',
        timestamp: iso,
        status: 'failed',
        description: 'The provider rejected or timed out the transaction.'
      });
    } else {
      base.push({
        title: 'Awaiting provider confirmation',
        timestamp: iso,
        status: 'pending',
        description: 'The payment status is pending final provider confirmation.'
      });
    }

    return base;
  }
}
