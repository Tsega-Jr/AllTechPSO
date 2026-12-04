import { Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { OwnerUnavailable } from '../../../shared/components/owner-unavailable/owner-unavailable';
import { PagedResult } from '../../../shared/models/identity';
import { AdminFinancialExceptionDto } from '../../../shared/models/payment';
import { FinanceBase, PagedQuery } from '../finance-pages';
import { FinBadge, FinPager } from '../finance-ui';

@Component({
  selector: 'app-financial-exceptions',
  standalone: true,
  imports: [FinBadge, FinPager, OwnerUnavailable],
  templateUrl: './financial-exceptions.html',
  styleUrl: '../finance.scss'
})
export class FinancialExceptions extends FinanceBase implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  readonly statuses = ['open', 'assigned', 'escalated', 'resolved'];
  readonly kinds = ['amount_mismatch', 'provider_missing', 'unknown_ref', 'duplicate', 'ledger_gap'];
  readonly status = signal('');
  readonly kind = signal('');

  readonly exceptions = new PagedQuery<AdminFinancialExceptionDto>(
    (page, size) => this.finance.get<PagedResult<AdminFinancialExceptionDto>>('admin/financial-exceptions', {
      pageNumber: page, pageSize: size,
      status: this.status() || undefined,
      kind: this.kind() || undefined
    }),
    rows => this.merchants.load(rows.filter(r => r.merchantId).map(r => r.merchantId!)).subscribe());

  ngOnInit(): void {
    const q = this.route.snapshot.queryParamMap;
    this.status.set(q.get('status') ?? '');
    this.exceptions.load();
  }

  open(e: AdminFinancialExceptionDto): void {
    this.router.navigate(['/financial-exceptions', e.id]);
  }

  applyFilters(): void {
    this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { status: this.status() || null },
      queryParamsHandling: 'merge',
      replaceUrl: true
    });
    this.exceptions.reset();
  }

  clearFilters(): void {
    this.status.set('');
    this.kind.set('');
    this.applyFilters();
  }

  inputValue(event: Event): string {
    return (event.target as HTMLSelectElement | HTMLInputElement).value;
  }
}
