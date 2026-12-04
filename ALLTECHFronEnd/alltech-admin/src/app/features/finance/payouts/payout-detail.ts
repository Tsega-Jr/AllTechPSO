import { Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { OwnerUnavailable } from '../../../shared/components/owner-unavailable/owner-unavailable';
import { AdminPayoutAttemptDto, AdminPayoutDto, AdminTimelineEventDto } from '../../../shared/models/payment';
import { actionLabel } from '../../approvals/approval-format';
import { FeeReasonDialog } from '../../fees/fee-reason-dialog';
import { FinanceDetailPage } from '../finance-pages';
import { FinanceAction, payoutActions } from '../finance.service';
import { FinBadge, FinStepper } from '../finance-ui';

@Component({
  selector: 'app-finance-payout-detail',
  standalone: true,
  imports: [RouterLink, FinBadge, FinStepper, FeeReasonDialog, OwnerUnavailable],
  templateUrl: './payout-detail.html',
  styleUrl: '../finance.scss'
})
export class PayoutDetail extends FinanceDetailPage<AdminPayoutDto> {
  readonly kind = 'payout' as const;
  readonly actionLabel = actionLabel;
  readonly attempts = signal<AdminPayoutAttemptDto[] | null>(null);
  readonly timeline = signal<AdminTimelineEventDto[]>([]);

  protected fetch(id: string) { return this.finance.payout(id); }

  protected loadExtras(record: AdminPayoutDto): void {
    this.finance.part<AdminPayoutAttemptDto[]>('payouts', record.id, 'attempts').subscribe({
      next: r => this.attempts.set(r.data ?? []),
      error: () => this.attempts.set([])
    });
    this.finance.part<AdminTimelineEventDto[]>('payouts', record.id, 'timeline').subscribe({
      next: r => this.timeline.set(r.data ?? []),
      error: () => this.timeline.set([])
    });
  }

  actionsFor(record: AdminPayoutDto): FinanceAction[] {
    return this.allowed(payoutActions(record));
  }
}
