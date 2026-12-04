import { Component } from '@angular/core';
import { OwnerUnavailable } from '../../../shared/components/owner-unavailable/owner-unavailable';
import { AdminSettlementDto } from '../../../shared/models/payment';
import { FeeReasonDialog } from '../../fees/fee-reason-dialog';
import { FinanceListPage } from '../finance-pages';
import { FinanceAction, settlementActions } from '../finance.service';
import { ReportExport } from '../report-export/report-export';
import { FinBadge } from '../finance-ui';

@Component({
  selector: 'app-finance-settlements',
  standalone: true,
  imports: [FinBadge, FeeReasonDialog, OwnerUnavailable, ReportExport],
  templateUrl: './settlements.html',
  styleUrl: '../finance.scss'
})
export class Settlements extends FinanceListPage<AdminSettlementDto> {
  readonly kind = 'settlements' as const;
  // Payment serializes SettlementBatchStatus by name.
  readonly statuses = ['Pending', 'Calculated', 'Approved', 'PaidOut', 'Failed'];

  actionsFor(row: AdminSettlementDto): FinanceAction[] {
    return this.allowed(settlementActions(row));
  }

  period(row: AdminSettlementDto): string {
    return `${this.day(row.periodStartUtc)} – ${this.day(row.periodEndUtc)}`;
  }
}
