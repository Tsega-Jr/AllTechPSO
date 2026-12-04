import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ApiService } from '../../../core/services/api.service';
import { OwnerUnavailable } from '../../../shared/components/owner-unavailable/owner-unavailable';
import { AdminLedgerEntryDto, AdminRefundDto, AdminTransactionDetailDto } from '../../../shared/models/payment';
import { actionLabel } from '../../approvals/approval-format';
import { FeeReasonDialog } from '../../fees/fee-reason-dialog';
import { FinanceDetailPage } from '../finance-pages';
import { FinanceAction, refundActions } from '../finance.service';
import { FinBadge, FinStepper } from '../finance-ui';

@Component({
  selector: 'app-finance-refund-detail',
  standalone: true,
  imports: [RouterLink, FinBadge, FinStepper, FeeReasonDialog, OwnerUnavailable],
  templateUrl: './refund-detail.html',
  styleUrl: '../finance.scss'
})
export class RefundDetail extends FinanceDetailPage<AdminRefundDto> {
  private readonly api = inject(ApiService);
  readonly kind = 'refund' as const;
  readonly actionLabel = actionLabel;
  readonly transaction = signal<AdminTransactionDetailDto | null>(null);
  readonly ledger = signal<AdminLedgerEntryDto[] | null>(null);

  protected fetch(id: string) { return this.finance.refund(id); }

  protected loadExtras(record: AdminRefundDto): void {
    this.finance.get<AdminLedgerEntryDto[]>(`admin/ledger/transactions/${record.id}`).subscribe({
      next: r => this.ledger.set(r.data ?? []),
      error: () => this.ledger.set([])
    });
    if (!record.originalTransactionId) return;
    this.api.get<AdminTransactionDetailDto>(`admin/transactions/${record.originalTransactionId}`).subscribe({
      next: r => this.transaction.set(r.data),
      error: () => this.transaction.set(null)
    });
  }

  actionsFor(record: AdminRefundDto): FinanceAction[] {
    return this.allowed(refundActions(record));
  }
}
