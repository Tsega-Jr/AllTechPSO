import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { OwnerUnavailable } from '../../../shared/components/owner-unavailable/owner-unavailable';
import { PagedResult } from '../../../shared/models/identity';
import {
  AdminFinancialSummaryDto, AdminReconciliationExceptionDto, AdminReconciliationRunDto
} from '../../../shared/models/payment';
import { FeeReasonDialog } from '../../fees/fee-reason-dialog';
import { FinanceBase, PagedQuery } from '../finance-pages';
import { FinanceAction, exceptionActions, reconciliationRunAction } from '../finance.service';
import { FinBadge, FinPager } from '../finance-ui';

type ReconTab = 'runs' | 'exceptions';

/** Provider adapter codes Payment accepts on a statement (same list as the statement upload page). */
export const RECON_PROVIDERS = ['TELEBIRR', 'CBEBIRR', 'MPESA', 'AWASH', 'CYBERSOURCE'];

/**
 * Reconciliation runs and exceptions from Payment's admin API. Starting a run and
 * resolving an exception are approval requests; Admin delivers them once approved.
 */
@Component({
  selector: 'app-finance-reconciliation',
  standalone: true,
  imports: [RouterLink, FinBadge, FinPager, FeeReasonDialog, OwnerUnavailable],
  templateUrl: './reconciliation-runs.html',
  styleUrl: '../finance.scss'
})
export class ReconciliationRuns extends FinanceBase implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  readonly providers = RECON_PROVIDERS;
  readonly runStatuses = ['pending', 'matched', 'partial', 'exception'];
  readonly exceptionStatuses = ['open', 'under_review', 'escalated', 'resolved'];
  readonly tab = signal<ReconTab>('runs');

  readonly runStatus = signal('');
  readonly runProvider = signal('');
  readonly exStatus = signal('open');
  readonly runProviderToStart = signal('');

  readonly summary = signal<AdminFinancialSummaryDto | null>(null);
  readonly summaryStatuses = computed(() =>
    Object.entries(this.summary()?.byStatus ?? {}).sort((a, b) => b[1] - a[1]).slice(0, 4));

  readonly runs = new PagedQuery<AdminReconciliationRunDto>(
    (page, size) => this.finance.get<PagedResult<AdminReconciliationRunDto>>('admin/reconciliation/runs', {
      pageNumber: page, pageSize: size, status: this.runStatus(), providerCode: this.runProvider()
    }));

  readonly exceptions = new PagedQuery<AdminReconciliationExceptionDto>(
    (page, size) => this.finance.get<PagedResult<AdminReconciliationExceptionDto>>('admin/reconciliation/exceptions', {
      pageNumber: page, pageSize: size, status: this.exStatus()
    }),
    rows => this.refreshApprovals(rows.map(r => r.id)));

  ngOnInit(): void {
    this.show(this.route.snapshot.queryParamMap.get('tab') === 'exceptions' ? 'exceptions' : 'runs', false);
    this.finance.get<AdminFinancialSummaryDto>('admin/reconciliation/summary').subscribe({
      next: r => this.summary.set(r.data),
      error: () => this.summary.set(null)
    });
  }

  show(tab: ReconTab, updateUrl = true): void {
    this.tab.set(tab);
    const list = tab === 'runs' ? this.runs : this.exceptions;
    if (!list.loaded()) list.load();
    if (updateUrl)
      this.router.navigate([], { relativeTo: this.route, queryParams: { tab }, queryParamsHandling: 'merge', replaceUrl: true });
  }

  canRequest(): boolean { return this.auth.hasPermission('settlement.view'); }

  requestRun(): void {
    this.ask(reconciliationRunAction(this.runProviderToStart(), 'ETB'));
  }

  actionsFor(e: AdminReconciliationExceptionDto): FinanceAction[] {
    return this.allowed(exceptionActions(e));
  }

  openRun(r: AdminReconciliationRunDto): void {
    this.router.navigate(['/reconciliation/runs', r.id]);
  }

  matchRate(r: AdminReconciliationRunDto): string {
    if (!r.totalLineItems) return '—';
    return `${Math.round((r.matchedCount / r.totalLineItems) * 1000) / 10}%`;
  }

  inputValue(event: Event): string {
    return (event.target as HTMLInputElement | HTMLSelectElement).value;
  }
}
