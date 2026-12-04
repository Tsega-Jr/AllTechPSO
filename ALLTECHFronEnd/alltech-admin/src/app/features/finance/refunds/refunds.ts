import { Component } from '@angular/core';
import { OwnerUnavailable } from '../../../shared/components/owner-unavailable/owner-unavailable';
import { AdminRefundDto } from '../../../shared/models/payment';
import { FeeReasonDialog } from '../../fees/fee-reason-dialog';
import { FinanceListPage } from '../finance-pages';
import { FinanceAction, refundActions } from '../finance.service';
import { ReportExport } from '../report-export/report-export';
import { FinBadge } from '../finance-ui';

@Component({
  selector: 'app-finance-refunds',
  standalone: true,
  imports: [FinBadge, FeeReasonDialog, OwnerUnavailable, ReportExport],
  templateUrl: './refunds.html',
  styleUrl: '../finance.scss'
})
export class Refunds extends FinanceListPage<AdminRefundDto> {
  readonly kind = 'refunds' as const;
  readonly statuses = ['pending', 'pending_approval', 'held', 'succeeded', 'failed', 'rejected', 'canceled'];

  actionsFor(row: AdminRefundDto): FinanceAction[] {
    return this.allowed(refundActions(row));
  }
}
