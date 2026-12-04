import { Component, OnInit, inject, signal } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../../core/services/api.service';
import { OwnerUnavailable } from '../../../shared/components/owner-unavailable/owner-unavailable';
import { ApiResponse } from '../../../shared/models/api-response';
import { AdminJobDto } from '../../../shared/models/payment';
import { humanize } from '../finance-format';
import { FinanceService } from '../finance.service';
import { FinBadge } from '../finance-ui';

interface ScheduleGroup {
  key: string;
  title: string;
  note: string;
  rows: AdminJobDto[] | null;
  error: string | null;
}

/** Settlement, payout and reconciliation schedules Payment runs. Read-only. */
@Component({
  selector: 'app-finance-schedules',
  standalone: true,
  imports: [FinBadge, OwnerUnavailable],
  templateUrl: './schedules.html',
  styleUrl: '../finance.scss'
})
export class Schedules implements OnInit {
  private readonly finance = inject(FinanceService);

  readonly humanize = humanize;
  readonly unavailable = signal(false);
  readonly groups = signal<ScheduleGroup[]>([
    { key: 'settlement-schedules', title: 'Settlement schedules', note: 'When Payment closes and calculates settlement batches.', rows: null, error: null },
    { key: 'payout-schedules', title: 'Payout schedules', note: 'When Payment creates payouts for authorized settlements.', rows: null, error: null },
    { key: 'reconciliation-schedules', title: 'Reconciliation schedules', note: 'When Payment matches provider statements.', rows: null, error: null }
  ]);

  ngOnInit(): void {
    for (const g of this.groups()) this.load(g.key, this.finance.get<AdminJobDto[]>(`admin/${g.key}`));
  }

  private load(key: string, source: Observable<ApiResponse<AdminJobDto[]>>): void {
    source.subscribe({
      next: r => this.patch(key, { rows: r.data ?? [], error: null }),
      error: e => {
        if (ApiService.isOwnerUnavailable(e)) this.unavailable.set(true);
        this.patch(key, { rows: [], error: ApiService.errorMessage(e) });
      }
    });
  }

  private patch(key: string, change: Partial<ScheduleGroup>): void {
    this.groups.update(list => list.map(g => (g.key === key ? { ...g, ...change } : g)));
  }
}
