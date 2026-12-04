import { Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { ApiService } from '../../../core/services/api.service';
import { OwnerUnavailable } from '../../../shared/components/owner-unavailable/owner-unavailable';
import { ApprovalDto } from '../../../shared/models/approval';
import { PagedResult } from '../../../shared/models/identity';
import { AdminLedgerAccountDto, AdminLedgerEntryDto, MerchantLedgerBalanceDto } from '../../../shared/models/payment';
import { FinanceBase, PagedQuery } from '../finance-pages';
import { FinBadge, FinPager } from '../finance-ui';
import { LedgerAdjustmentDialog } from './ledger-adjustment-dialog';

/** One ledger account: running totals, the owning merchant's balance and every entry on it. */
@Component({
  selector: 'app-finance-ledger-account',
  standalone: true,
  imports: [RouterLink, FinBadge, FinPager, LedgerAdjustmentDialog, OwnerUnavailable],
  templateUrl: './ledger-account.html',
  styleUrl: '../finance.scss'
})
export class LedgerAccount extends FinanceBase implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  readonly id = signal('');
  readonly account = signal<AdminLedgerAccountDto | null>(null);
  readonly balance = signal<MerchantLedgerBalanceDto | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly unavailable = signal(false);
  readonly adjustSide = signal<'debit' | 'credit' | null>(null);

  readonly entries = new PagedQuery<AdminLedgerEntryDto>(
    (page, size) => this.finance.get<PagedResult<AdminLedgerEntryDto>>('admin/ledger/entries', {
      pageNumber: page, pageSize: size, accountId: this.id(), sortBy: 'postingDateUtc', sortDirection: 'desc'
    }));

  ngOnInit(): void {
    this.id.set(this.route.snapshot.paramMap.get('id') ?? '');
    this.finance.get<AdminLedgerAccountDto>(`admin/ledger/accounts/${this.id()}`).subscribe({
      next: r => {
        const a = r.data;
        this.account.set(a);
        this.loading.set(false);
        if (!a) return;
        this.entries.load();
        if (a.merchantId) {
          this.merchants.load([a.merchantId]).subscribe();
          this.finance.get<MerchantLedgerBalanceDto>(`admin/ledger/merchants/${a.merchantId}/balance`, { currency: a.currency })
            .subscribe({ next: b => this.balance.set(b.data), error: () => this.balance.set(null) });
        }
      },
      error: e => {
        this.loading.set(false);
        if (ApiService.isOwnerUnavailable(e)) this.unavailable.set(true);
        else this.error.set(ApiService.errorMessage(e));
      }
    });
  }

  canAdjust(): boolean { return this.auth.hasPermission('payments.manage'); }

  owner(merchantId: string | null | undefined): string {
    return merchantId ? this.merchants.name(merchantId) : 'Platform';
  }

  adjusted(approval: ApprovalDto | null): void {
    this.adjustSide.set(null);
    if (approval) this.router.navigate(['/approvals', approval.id]);
  }

  copy(value: string | null | undefined): void {
    if (!value) return;
    navigator.clipboard?.writeText(value).then(() => this.toast.show('Copied to clipboard.', 'info'));
  }
}
