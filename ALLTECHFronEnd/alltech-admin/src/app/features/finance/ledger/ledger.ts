import { Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { OwnerUnavailable } from '../../../shared/components/owner-unavailable/owner-unavailable';
import { ApprovalDto } from '../../../shared/models/approval';
import { PagedResult } from '../../../shared/models/identity';
import { AdminLedgerAccountDto, AdminLedgerEntryDto } from '../../../shared/models/payment';
import { FinanceBase, PagedQuery } from '../finance-pages';
import { FinBadge, FinPager } from '../finance-ui';
import { LedgerAdjustmentDialog } from './ledger-adjustment-dialog';

type LedgerTab = 'accounts' | 'entries';

const ids = (values: (string | null | undefined)[]) => values.filter((v): v is string => !!v);
const isoStart = (d: string) => (d ? new Date(`${d}T00:00:00`).toISOString() : undefined);
const isoEnd = (d: string) => (d ? new Date(`${d}T23:59:59.999`).toISOString() : undefined);

/** Payment's double-entry ledger: accounts with balances, and every posted entry. Read-only. */
@Component({
  selector: 'app-finance-ledger',
  standalone: true,
  imports: [RouterLink, FinBadge, FinPager, LedgerAdjustmentDialog, OwnerUnavailable],
  templateUrl: './ledger.html',
  styleUrl: '../finance.scss'
})
export class Ledger extends FinanceBase implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  readonly currencies = ['ETB', 'USD'];
  readonly accountTypes = ['merchant_balance', 'platform_fee', 'external_clearing', 'payout_clearing'];
  readonly tab = signal<LedgerTab>('accounts');

  // Accounts filters
  readonly accSearch = signal('');
  readonly accCurrency = signal('');
  readonly merchantId = signal('');

  // Entries filters
  readonly entSearch = signal('');
  readonly entType = signal('');
  readonly entCurrency = signal('');
  readonly entStart = signal('');
  readonly entEnd = signal('');
  readonly transactionId = signal('');

  readonly adjustOpen = signal(false);

  readonly accounts = new PagedQuery<AdminLedgerAccountDto>(
    (page, size) => this.finance.get<PagedResult<AdminLedgerAccountDto>>('admin/ledger/accounts', {
      pageNumber: page, pageSize: size, search: this.accSearch().trim(),
      currency: this.accCurrency(), merchantId: this.merchantId()
    }),
    rows => this.merchants.load(ids(rows.map(r => r.merchantId))).subscribe());

  readonly entries = new PagedQuery<AdminLedgerEntryDto>(
    (page, size) => this.finance.get<PagedResult<AdminLedgerEntryDto>>('admin/ledger/entries', {
      pageNumber: page, pageSize: size, search: this.entSearch().trim(), entryType: this.entType(),
      currency: this.entCurrency(), merchantId: this.merchantId(), transactionId: this.transactionId().trim(),
      startDate: isoStart(this.entStart()), endDate: isoEnd(this.entEnd()),
      sortBy: 'postingDateUtc', sortDirection: 'desc'
    }),
    rows => this.merchants.load(ids(rows.map(r => r.merchantId))).subscribe());

  ngOnInit(): void {
    const q = this.route.snapshot.queryParamMap;
    this.merchantId.set(q.get('merchantId') ?? '');
    this.transactionId.set(q.get('transactionId') ?? '');
    this.show(q.get('tab') === 'entries' || this.transactionId() ? 'entries' : 'accounts', false);
  }

  canAdjust(): boolean { return this.auth.hasPermission('payments.manage'); }

  show(tab: LedgerTab, updateUrl = true): void {
    this.tab.set(tab);
    const list = tab === 'accounts' ? this.accounts : this.entries;
    if (!list.loaded()) list.load();
    if (updateUrl)
      this.router.navigate([], { relativeTo: this.route, queryParams: { tab }, queryParamsHandling: 'merge', replaceUrl: true });
  }

  clearMerchant(): void {
    this.merchantId.set('');
    this.router.navigate([], { relativeTo: this.route, queryParams: { merchantId: null }, queryParamsHandling: 'merge', replaceUrl: true });
    this.accounts.reset();
    if (this.entries.loaded()) this.entries.reset();
  }

  clearAccountFilters(): void {
    this.accSearch.set(''); this.accCurrency.set('');
    this.accounts.reset();
  }

  clearEntryFilters(): void {
    this.entSearch.set(''); this.entType.set(''); this.entCurrency.set(''); this.entStart.set(''); this.entEnd.set('');
    this.transactionId.set('');
    this.entries.reset();
  }

  openAccount(a: AdminLedgerAccountDto): void {
    this.router.navigate(['/ledger/accounts', a.id]);
  }

  owner(merchantId: string | null | undefined): string {
    return merchantId ? this.merchants.name(merchantId) : 'Platform';
  }

  adjusted(approval: ApprovalDto | null): void {
    this.adjustOpen.set(false);
    if (approval) this.router.navigate(['/approvals', approval.id]);
  }

  inputValue(event: Event): string {
    return (event.target as HTMLInputElement | HTMLSelectElement).value;
  }
}
