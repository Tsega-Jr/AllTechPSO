import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { ApiService } from '../../../core/services/api.service';
import { OwnerUnavailable } from '../../../shared/components/owner-unavailable/owner-unavailable';
import { AdminReconciliationExceptionDto, AdminReconciliationRunDto } from '../../../shared/models/payment';
import { FeeReasonDialog } from '../../fees/fee-reason-dialog';
import { FinanceBase } from '../finance-pages';
import { FinanceAction, exceptionActions } from '../finance.service';
import { FinBadge } from '../finance-ui';

/** One reconciliation run (a provider statement after matching) and its line items. */
@Component({
  selector: 'app-finance-reconciliation-run',
  standalone: true,
  imports: [RouterLink, FinBadge, FeeReasonDialog, OwnerUnavailable],
  templateUrl: './reconciliation-run.html',
  styleUrl: '../finance.scss'
})
export class ReconciliationRun extends FinanceBase implements OnInit {
  private readonly route = inject(ActivatedRoute);

  readonly matchStatuses = ['matched', 'unmatched', 'disputed'];
  readonly id = signal('');
  readonly run = signal<AdminReconciliationRunDto | null>(null);
  readonly items = signal<AdminReconciliationExceptionDto[] | null>(null);
  readonly matchFilter = signal('');
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly unavailable = signal(false);

  readonly matchRate = computed(() => {
    const r = this.run();
    return r && r.totalLineItems ? `${Math.round((r.matchedCount / r.totalLineItems) * 1000) / 10}%` : '—';
  });

  ngOnInit(): void {
    this.id.set(this.route.snapshot.paramMap.get('id') ?? '');
    this.finance.get<AdminReconciliationRunDto>(`admin/reconciliation/runs/${this.id()}`).subscribe({
      next: r => {
        this.run.set(r.data);
        this.loading.set(false);
        if (r.data?.merchantId) this.merchants.load([r.data.merchantId]).subscribe();
        if (r.data) this.loadItems();
      },
      error: e => {
        this.loading.set(false);
        if (ApiService.isOwnerUnavailable(e)) this.unavailable.set(true);
        else this.error.set(ApiService.errorMessage(e));
      }
    });
  }

  loadItems(): void {
    this.items.set(null);
    this.finance.get<AdminReconciliationExceptionDto[]>(`admin/reconciliation/runs/${this.id()}/items`, { matchStatus: this.matchFilter() })
      .subscribe({
        next: r => {
          const rows = r.data ?? [];
          this.items.set(rows);
          this.refreshApprovals(rows.filter(i => i.matchStatus !== 'matched').map(i => i.id));
        },
        error: () => this.items.set([])
      });
  }

  actionsFor(e: AdminReconciliationExceptionDto): FinanceAction[] {
    return this.allowed(exceptionActions(e));
  }

  inputValue(event: Event): string {
    return (event.target as HTMLSelectElement).value;
  }
}
