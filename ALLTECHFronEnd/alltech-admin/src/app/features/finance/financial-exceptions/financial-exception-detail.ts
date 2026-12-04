import { Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { ApiService } from '../../../core/services/api.service';
import { OwnerUnavailable } from '../../../shared/components/owner-unavailable/owner-unavailable';
import { AdminFinancialExceptionDto } from '../../../shared/models/payment';
import { FeeReasonDialog } from '../../fees/fee-reason-dialog';
import { FinanceBase } from '../finance-pages';
import { FinanceAction, financialExceptionActions } from '../finance.service';
import { FinBadge } from '../finance-ui';

@Component({
  selector: 'app-financial-exception-detail',
  standalone: true,
  imports: [RouterLink, FinBadge, FeeReasonDialog, OwnerUnavailable],
  templateUrl: './financial-exception-detail.html',
  styleUrl: '../finance.scss'
})
export class FinancialExceptionDetail extends FinanceBase implements OnInit {
  private readonly route = inject(ActivatedRoute);

  readonly exception = signal<AdminFinancialExceptionDto | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly unavailable = signal(false);

  ngOnInit(): void {
    const id = this.route.snapshot.paramMap.get('id') ?? '';
    this.finance.get<AdminFinancialExceptionDto>(`admin/financial-exceptions/${id}`).subscribe({
      next: r => {
        this.exception.set(r.data);
        this.loading.set(false);
        if (!r.data) return;
        if (r.data.merchantId) this.merchants.load([r.data.merchantId]).subscribe();
        this.refreshApprovals([r.data.id]);
      },
      error: e => {
        this.loading.set(false);
        if (ApiService.isOwnerUnavailable(e)) this.unavailable.set(true);
        else this.error.set(ApiService.errorMessage(e));
      }
    });
  }

  actionsFor(e: AdminFinancialExceptionDto): FinanceAction[] {
    return this.allowed(financialExceptionActions(e));
  }

  copy(value: string | null | undefined): void {
    if (!value) return;
    navigator.clipboard?.writeText(value).then(() => this.toast.show('Copied to clipboard.', 'info'));
  }
}
