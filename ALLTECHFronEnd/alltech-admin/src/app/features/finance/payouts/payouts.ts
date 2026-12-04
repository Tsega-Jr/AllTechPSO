import { Component } from '@angular/core';
import { OwnerUnavailable } from '../../../shared/components/owner-unavailable/owner-unavailable';
import { AdminPayoutDto } from '../../../shared/models/payment';
import { FeeReasonDialog } from '../../fees/fee-reason-dialog';
import { FinanceListPage } from '../finance-pages';
import { FinanceAction, payoutActions } from '../finance.service';
import { ReportExport } from '../report-export/report-export';
import { FinBadge } from '../finance-ui';

@Component({
  selector: 'app-finance-payouts',
  standalone: true,
  imports: [FinBadge, FeeReasonDialog, OwnerUnavailable, ReportExport],
  templateUrl: './payouts.html',
  styleUrl: '../finance.scss'
})
export class Payouts extends FinanceListPage<AdminPayoutDto> {
  readonly kind = 'payouts' as const;
  readonly statuses = ['pending', 'pending_approval', 'in_transit', 'paid', 'failed', 'canceled', 'unknown'];

  actionsFor(row: AdminPayoutDto): FinanceAction[] {
    return this.allowed(payoutActions(row));
  }
}
