import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';

import { ApiService } from '../../core/services/api.service';
import { ModeService } from '../../core/services/mode.service';
import { PagedResult } from '../../shared/models/api-response';

interface MerchantCustomerListItemDto {
  id: string;
  merchantId: string;
  name: string | null;
  maskedEmail: string | null;
  maskedPhone: string | null;
  transactionCount: number;
  totalAmount: number;
  currency: string;
  lastTransactionAtUtc: string | null;
}

export interface Customer {
  id: string;
  name: string;
  email: string;
  phone: string;
  transactions: number;
  totalAmount: number;
  total: string;
  lastSeen: string;
  lastSeenTimestamp: number;
  segment: 'VIP' | 'FREQUENT' | 'REGULAR';
}

type CustomerSegmentFilter = 'ALL' | 'VIP' | 'FREQUENT' | 'REGULAR';
type CustomerSort = 'recent' | 'volume' | 'transactions' | 'name';

@Component({
  selector: 'app-customers',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './customers.html',
  styleUrl: './customers.scss'
})
export class Customers implements OnInit {
  private readonly api = inject(ApiService);
  private readonly modeService = inject(ModeService);

  readonly isTestMode = this.modeService.isTestMode;

  readonly searchQuery = signal<string>('');
  readonly segmentFilter = signal<CustomerSegmentFilter>('ALL');
  readonly sortBy = signal<CustomerSort>('recent');

  readonly isLoading = signal<boolean>(false);
  readonly loadError = signal<string | null>(null);

  private readonly liveCustomers = signal<Customer[]>([]);

  readonly filtered = computed<Customer[]>(() => {
    const q = this.searchQuery().trim().toLowerCase();
    const segment = this.segmentFilter();
    const sort = this.sortBy();

    let list = this.liveCustomers().filter((c) => {
      if (q) {
        const matchesName = c.name.toLowerCase().includes(q);
        const matchesEmail = c.email.toLowerCase().includes(q);
        const matchesPhone = c.phone.toLowerCase().includes(q);
        if (!matchesName && !matchesEmail && !matchesPhone) {
          return false;
        }
      }

      if (segment !== 'ALL' && c.segment !== segment) {
        return false;
      }

      return true;
    });

    list = list.slice().sort((a, b) => {
      if (sort === 'volume') {
        return b.totalAmount - a.totalAmount;
      } else if (sort === 'transactions') {
        return b.transactions - a.transactions;
      } else if (sort === 'name') {
        return a.name.localeCompare(b.name);
      }
      return b.lastSeenTimestamp - a.lastSeenTimestamp;
    });

    return list;
  });

  ngOnInit(): void {
    // Customer directory aggregated by the Payment service for the authenticated merchant.
    // pageSize is capped at 100 by the API; search/segment/sort are applied to that window.
    this.load();
  }

  load(): void {
    this.isLoading.set(true);
    this.loadError.set(null);

    this.api
      .get<PagedResult<MerchantCustomerListItemDto>>('merchants/me/customers', { page: 1, pageSize: 100 })
      .subscribe({
        next: (response) => {
          const items = Array.isArray(response?.data?.items) ? response.data.items : [];
          this.liveCustomers.set(items.map((item) => this.toCustomer(item)));
          this.isLoading.set(false);
        },
        error: () => {
          this.liveCustomers.set([]);
          this.loadError.set('Customer records could not be loaded. Please try again.');
          this.isLoading.set(false);
        }
      });
  }

  retry(): void {
    this.load();
  }

  onSearchInput(value: string): void {
    this.searchQuery.set(value);
  }

  onSegmentChange(value: CustomerSegmentFilter): void {
    this.segmentFilter.set(value);
  }

  onSortChange(value: CustomerSort): void {
    this.sortBy.set(value);
  }

  clearSearch(): void {
    this.searchQuery.set('');
  }

  private formatUiAmount(value: number | null | undefined): string {
    const numeric = Number(value ?? 0);
    if (!Number.isFinite(numeric)) return '0';

    const sign = numeric < 0 ? '-' : '';
    const abs = Math.abs(numeric);
    return `${sign}${abs.toString().replace(/(\.\d*?)0+$/, '$1').replace(/\.$/, '')}`;
  }

  private toCustomer(item: MerchantCustomerListItemDto): Customer {
    // Payment intent amounts are provided in the API as already-normalized values for display; do not divide by 100 here.
    const totalAmount = Number(item.totalAmount || 0);
    const lastSeenTimestamp = item.lastTransactionAtUtc
      ? new Date(item.lastTransactionAtUtc).getTime()
      : 0;

    return {
      id: item.id,
      name: item.name?.trim() || 'Unnamed customer',
      email: item.maskedEmail || '—',
      phone: item.maskedPhone || '—',
      transactions: item.transactionCount,
      totalAmount,
      total: this.formatUiAmount(totalAmount),
      lastSeen: this.relativeTime(lastSeenTimestamp),
      lastSeenTimestamp,
      segment: this.classify(totalAmount, item.transactionCount)
    };
  }

  private classify(totalAmount: number, transactionCount: number): Customer['segment'] {
    if (totalAmount >= 15000) return 'VIP';
    if (transactionCount >= 5) return 'FREQUENT';
    return 'REGULAR';
  }

  private relativeTime(timestamp: number): string {
    if (!timestamp) return '—';
    const diffMinutes = Math.floor((Date.now() - timestamp) / 60000);
    if (diffMinutes < 60) return diffMinutes <= 1 ? 'Just now' : `${diffMinutes}m ago`;
    const diffHours = Math.floor(diffMinutes / 60);
    if (diffHours < 24) return `${diffHours}h ago`;
    const diffDays = Math.floor(diffHours / 24);
    if (diffDays < 30) return `${diffDays}d ago`;
    return new Date(timestamp).toLocaleDateString('en-US', { month: 'short', day: 'numeric', year: 'numeric' });
  }
}
