import { Component, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../../core/services/api.service';
import { MerchantNameCache } from '../../../core/services/merchant-names.service';
import { ToastService } from '../../../core/services/toast.service';
import { ApprovalDto } from '../../../shared/models/approval';
import { PagedResult } from '../../../shared/models/identity';
import { AdminLedgerAccountDto } from '../../../shared/models/payment';
import { humanize, money } from '../finance-format';
import { FinanceService, ledgerAdjustmentAction } from '../finance.service';

/**
 * Collects a two-sided ledger adjustment and raises it as an approval request
 * ("ledger.adjustment.post"). Payment posts it only after a second person approves.
 */
@Component({
  selector: 'app-ledger-adjustment-dialog',
  standalone: true,
  imports: [FormsModule],
  template: `
    <div class="scrim" (click)="cancelled.emit()"></div>
    <div class="modal modal-lg" role="dialog" aria-modal="true" aria-labelledby="adj-title">
      <div class="modal-head">
        <h3 id="adj-title">Request ledger adjustment</h3>
        <button class="icon-btn" type="button" (click)="cancelled.emit()" aria-label="Close">✕</button>
      </div>
      <p class="confirm-text">Nothing is posted now. The request goes to the approval queue; once approved, Payment posts one debit and one credit for the same amount.</p>

      <div class="form-row" style="margin-top: 14px">
        <div class="field">
          <label for="adj-currency">Currency</label>
          <select id="adj-currency" [ngModel]="currency()" (ngModelChange)="setCurrency($event)">
            @for (c of currencies; track c) { <option [value]="c">{{ c }}</option> }
          </select>
        </div>
        <div class="field">
          <label for="adj-amount">Amount ({{ currency() }})</label>
          <input id="adj-amount" type="number" min="0.01" step="0.01" placeholder="0.00" [ngModel]="amount()" (ngModelChange)="amount.set($event)" />
        </div>
      </div>

      <div class="form-row">
        <div class="field">
          <label for="adj-debit">Debit account</label>
          <select id="adj-debit" [ngModel]="debitId()" (ngModelChange)="debitId.set($event)" [disabled]="loading()">
            <option value="">{{ loading() ? 'Loading accounts…' : 'Choose an account' }}</option>
            @for (a of accounts(); track a.id) { <option [value]="a.id">{{ label(a) }}</option> }
          </select>
        </div>
        <div class="field">
          <label for="adj-credit">Credit account</label>
          <select id="adj-credit" [ngModel]="creditId()" (ngModelChange)="creditId.set($event)" [disabled]="loading()">
            <option value="">{{ loading() ? 'Loading accounts…' : 'Choose an account' }}</option>
            @for (a of accounts(); track a.id) { <option [value]="a.id">{{ label(a) }}</option> }
          </select>
        </div>
      </div>
      @if (debitId() && debitId() === creditId()) { <p class="field-error">Debit and credit accounts must be different.</p> }

      <div class="field">
        <label for="adj-reason">Reason</label>
        <textarea id="adj-reason" rows="3" placeholder="At least 5 characters, e.g. the ticket or reconciliation exception this corrects"
                  [ngModel]="reason()" (ngModelChange)="reason.set($event)"></textarea>
      </div>

      @if (preview(); as p) { <p class="side-note">{{ p }}</p> }

      <div class="modal-foot">
        <button class="btn btn-ghost btn-sm" type="button" (click)="cancelled.emit()" [disabled]="busy()">Cancel</button>
        <button class="btn btn-primary btn-sm" type="button" [disabled]="!valid() || busy()" (click)="send()">
          {{ busy() ? 'Submitting…' : 'Submit for approval' }}
        </button>
      </div>
    </div>
  `,
  styles: [`.field-error { margin: -6px 0 12px; color: #b42318; font-size: 12.5px; }`]
})
export class LedgerAdjustmentDialog implements OnInit {
  private readonly api = inject(ApiService);
  private readonly finance = inject(FinanceService);
  private readonly toast = inject(ToastService);
  private readonly merchants = inject(MerchantNameCache);

  /** Pre-selects this account on one side of the adjustment. */
  readonly account = input<AdminLedgerAccountDto | null>(null);
  readonly side = input<'debit' | 'credit'>('debit');

  readonly submitted = output<ApprovalDto | null>();
  readonly cancelled = output<void>();

  readonly currencies = ['ETB', 'USD'];
  readonly currency = signal('ETB');
  readonly amount = signal<number | null>(null);
  readonly debitId = signal('');
  readonly creditId = signal('');
  readonly reason = signal('');
  readonly accounts = signal<AdminLedgerAccountDto[]>([]);
  readonly loading = signal(false);
  readonly busy = signal(false);

  readonly amountMinor = computed(() => {
    const v = Number(this.amount());
    return Number.isFinite(v) && v > 0 ? Math.round(v * 100) : 0;
  });

  readonly valid = computed(() =>
    this.amountMinor() > 0 && !!this.debitId() && !!this.creditId() &&
    this.debitId() !== this.creditId() && this.reason().trim().length >= 5);

  readonly preview = computed(() => {
    const debit = this.find(this.debitId());
    const credit = this.find(this.creditId());
    if (!debit || !credit || !this.amountMinor()) return null;
    return `Debit ${this.label(debit)} and credit ${this.label(credit)} by ${money(this.amountMinor(), this.currency())}.`;
  });

  ngOnInit(): void {
    const a = this.account();
    if (a) {
      this.currency.set(a.currency);
      if (this.side() === 'debit') this.debitId.set(a.id); else this.creditId.set(a.id);
    }
    this.loadAccounts();
  }

  setCurrency(currency: string): void {
    this.currency.set(currency);
    const keep = this.account();
    this.debitId.set(keep && keep.currency === currency && this.side() === 'debit' ? keep.id : '');
    this.creditId.set(keep && keep.currency === currency && this.side() === 'credit' ? keep.id : '');
    this.loadAccounts();
  }

  label(a: AdminLedgerAccountDto): string {
    const owner = a.merchantId ? this.merchants.name(a.merchantId) : 'Platform';
    return `${a.name} · ${humanize(a.type)} · ${owner}`;
  }

  send(): void {
    const debit = this.find(this.debitId());
    const credit = this.find(this.creditId());
    if (!this.valid() || !debit || !credit) return;
    const action = ledgerAdjustmentAction({
      debitAccountId: debit.id, creditAccountId: credit.id, amountMinor: this.amountMinor(),
      currency: this.currency(), merchantId: debit.merchantId ?? credit.merchantId ?? null
    }, this.label(debit), this.label(credit));

    this.busy.set(true);
    this.finance.requestApproval(action, this.reason().trim()).subscribe({
      next: r => {
        this.busy.set(false);
        this.toast.success('Ledger adjustment submitted for approval. Nothing is posted until it is approved.', 'Approval requested');
        this.submitted.emit(r.data);
      },
      error: e => {
        this.busy.set(false);
        this.toast.error(ApiService.errorMessage(e));
      }
    });
  }

  private find(id: string): AdminLedgerAccountDto | undefined {
    return this.accounts().find(a => a.id === id) ?? (this.account()?.id === id ? this.account()! : undefined);
  }

  private loadAccounts(): void {
    this.loading.set(true);
    this.api.get<PagedResult<AdminLedgerAccountDto>>('admin/ledger/accounts', { pageNumber: 1, pageSize: 100, currency: this.currency() })
      .subscribe({
        next: r => {
          const list = r.data?.items ?? [];
          const pinned = this.account();
          this.accounts.set(pinned && pinned.currency === this.currency() && !list.some(a => a.id === pinned.id) ? [pinned, ...list] : list);
          this.loading.set(false);
          this.merchants.load(list.map(a => a.merchantId).filter((id): id is string => !!id)).subscribe();
        },
        error: e => {
          this.loading.set(false);
          this.toast.error(ApiService.errorMessage(e));
        }
      });
  }
}
