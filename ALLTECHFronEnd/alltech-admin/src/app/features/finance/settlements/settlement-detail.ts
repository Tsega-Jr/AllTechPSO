import { Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { OwnerUnavailable } from '../../../shared/components/owner-unavailable/owner-unavailable';
import { AdminSettlementDto, AdminSettlementItemDto, AdminTimelineEventDto } from '../../../shared/models/payment';
import { actionLabel } from '../../approvals/approval-format';
import { FeeReasonDialog } from '../../fees/fee-reason-dialog';
import { FinanceDetailPage } from '../finance-pages';
import { FinanceAction, settlementActions } from '../finance.service';
import { FinBadge, FinStepper } from '../finance-ui';

@Component({
  selector: 'app-finance-settlement-detail',
  standalone: true,
  imports: [RouterLink, FinBadge, FinStepper, FeeReasonDialog, OwnerUnavailable],
  templateUrl: './settlement-detail.html',
  styleUrl: '../finance.scss'
})
export class SettlementDetail extends FinanceDetailPage<AdminSettlementDto> {
  readonly kind = 'settlement' as const;
  readonly actionLabel = actionLabel;
  readonly items = signal<AdminSettlementItemDto[] | null>(null);
  readonly timeline = signal<AdminTimelineEventDto[]>([]);

  protected fetch(id: string) { return this.finance.settlement(id); }

  protected loadExtras(record: AdminSettlementDto): void {
    this.finance.part<AdminSettlementItemDto[]>('settlements', record.id, 'items').subscribe({
      next: r => this.items.set(r.data ?? []),
      error: () => this.items.set([])
    });
    this.finance.part<AdminTimelineEventDto[]>('settlements', record.id, 'timeline').subscribe({
      next: r => this.timeline.set(r.data ?? []),
      error: () => this.timeline.set([])
    });
  }

  actionsFor(record: AdminSettlementDto): FinanceAction[] {
    return this.allowed(settlementActions(record));
  }
}
