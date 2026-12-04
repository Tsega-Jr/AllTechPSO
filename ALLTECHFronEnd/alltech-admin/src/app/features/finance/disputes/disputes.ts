import { Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { OwnerUnavailable } from '../../../shared/components/owner-unavailable/owner-unavailable';
import { PagedResult } from '../../../shared/models/identity';
import { AdminDisputeDto } from '../../../shared/models/payment';
import { FinanceBase, PagedQuery } from '../finance-pages';
import { FinBadge, FinPager } from '../finance-ui';

type DisputeTab = 'disputes' | 'investigations';

/**
 * Disputes and chargebacks, plus other risk investigations, from Payment. Read-only:
 * Payment exposes no dispute decision (accept, contest, evidence) to Admin yet.
 */
@Component({
  selector: 'app-finance-disputes',
  standalone: true,
  imports: [FinBadge, FinPager, OwnerUnavailable],
  templateUrl: './disputes.html',
  styleUrl: '../finance.scss'
})
export class Disputes extends FinanceBase implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  readonly statuses = ['open', 'under_review', 'won', 'lost', 'closed'];
  readonly tab = signal<DisputeTab>('disputes');
  readonly status = signal('');

  readonly disputes = new PagedQuery<AdminDisputeDto>(
    (page, size) => this.finance.get<PagedResult<AdminDisputeDto>>('admin/disputes', {
      pageNumber: page, pageSize: size, status: this.status()
    }),
    rows => this.merchants.load(rows.map(r => r.merchantId)).subscribe());

  readonly investigations = new PagedQuery<AdminDisputeDto>(
    (page, size) => this.finance.get<PagedResult<AdminDisputeDto>>('admin/risk/investigations', { pageNumber: page, pageSize: size }),
    rows => this.merchants.load(rows.map(r => r.merchantId)).subscribe());

  ngOnInit(): void {
    this.show(this.route.snapshot.queryParamMap.get('tab') === 'investigations' ? 'investigations' : 'disputes', false);
  }

  show(tab: DisputeTab, updateUrl = true): void {
    this.tab.set(tab);
    const list = this.list();
    if (!list.loaded()) list.load();
    if (updateUrl)
      this.router.navigate([], { relativeTo: this.route, queryParams: { tab }, queryParamsHandling: 'merge', replaceUrl: true });
  }

  list(): PagedQuery<AdminDisputeDto> {
    return this.tab() === 'disputes' ? this.disputes : this.investigations;
  }

  open(d: AdminDisputeDto): void {
    this.router.navigate(['/disputes', d.id]);
  }

  /** Days left before the response deadline; negative once it has passed. */
  daysLeft(d: AdminDisputeDto): number | null {
    if (!d.deadlineUtc || d.resolvedAtUtc) return null;
    return Math.ceil((new Date(d.deadlineUtc).getTime() - Date.now()) / 86_400_000);
  }

  inputValue(event: Event): string {
    return (event.target as HTMLSelectElement).value;
  }
}
