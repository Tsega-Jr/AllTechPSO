import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { AdminMerchantListItemDto } from '../../shared/models/admin';
import { ApprovalDto } from '../../shared/models/approval';
import { FeePlanDto, FeePlanListItemDto, FeePlanVersionDto, FeeRuleDto, MerchantFeeOverrideDto } from '../../shared/models/fees';
import { PagedResult } from '../../shared/models/identity';
import {
  FEE_OVERRIDES, etbToMinor, fmtDate, fmtMoney, fmtPercent, humanize, localInputToIso, percentToBps, pillStatus,
  ruleScope, ruleSummary, shortId
} from './fee-format';
import { FeeReasonDialog } from './fee-reason-dialog';

@Component({
  selector: 'app-merchant-fee-overrides',
  standalone: true,
  imports: [FormsModule, RouterLink, FeeReasonDialog],
  templateUrl: './merchant-fee-overrides.html',
  styleUrl: './fees.scss'
})
export class MerchantFeeOverrides implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);

  readonly canManage = FEE_OVERRIDES.some(p => this.auth.hasPermission(p));

  readonly items = signal<MerchantFeeOverrideDto[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly status = signal('');
  readonly search = signal('');
  readonly busy = signal(false);
  readonly revoking = signal<MerchantFeeOverrideDto | null>(null);

  // Request form
  readonly open = signal(false);
  readonly merchants = signal<AdminMerchantListItemDto[]>([]);
  readonly merchantsUnavailable = signal(false);
  readonly plans = signal<FeePlanListItemDto[]>([]);
  readonly merchantId = signal('');
  readonly merchantManual = signal('');
  readonly planId = signal('');
  readonly version = signal<FeePlanVersionDto | null>(null);
  readonly ruleId = signal('');
  readonly percent = signal<number | null>(null);
  readonly fixedEtb = signal<number | null>(null);
  readonly minEtb = signal<number | null>(null);
  readonly maxEtb = signal<number | null>(null);
  readonly effectiveFrom = signal('');
  readonly expiresAt = signal('');
  readonly reason = signal('');

  readonly rule = computed<FeeRuleDto | null>(() => this.version()?.rules.find(r => r.id === this.ruleId()) ?? null);
  readonly chosenMerchantId = computed(() => this.merchantId() || this.merchantManual().trim());
  readonly canRequest = computed(() =>
    /^[0-9a-f-]{36}$/i.test(this.chosenMerchantId()) && !!this.rule() && this.reason().trim().length >= 5 &&
    [this.percent(), this.fixedEtb(), this.minEtb(), this.maxEtb()].some(v => v !== null && v !== undefined && String(v) !== ''));

  readonly filtered = computed(() => {
    const s = this.search().trim().toLowerCase();
    return this.items().filter(o => !s || (o.merchantName ?? '').toLowerCase().includes(s) || o.merchantId.includes(s) ||
      o.planCode.toLowerCase().includes(s) || o.ruleName.toLowerCase().includes(s));
  });

  readonly fmtDate = fmtDate;
  readonly fmtMoney = fmtMoney;
  readonly fmtPercent = fmtPercent;
  readonly humanize = humanize;
  readonly pillStatus = pillStatus;
  readonly ruleSummary = ruleSummary;
  readonly ruleScope = ruleScope;
  readonly shortId = shortId;

  ngOnInit(): void { this.load(); }

  load(): void {
    this.loading.set(true);
    this.api.get<MerchantFeeOverrideDto[]>('admin/fees/overrides', { status: this.status() || undefined }).subscribe({
      next: r => { this.items.set(r.data ?? []); this.loading.set(false); this.error.set(null); },
      error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); }
    });
  }

  negotiated(o: MerchantFeeOverrideDto): string {
    const parts: string[] = [];
    if (o.overridePercentageBps !== null) parts.push(fmtPercent(o.overridePercentageBps));
    if (o.overrideFixedAmountMinor !== null) parts.push(fmtMoney(o.overrideFixedAmountMinor));
    if (o.overrideMinFeeMinor !== null) parts.push(`min ${fmtMoney(o.overrideMinFeeMinor)}`);
    if (o.overrideMaxFeeMinor !== null) parts.push(`max ${fmtMoney(o.overrideMaxFeeMinor)}`);
    return parts.join(' · ') || '—';
  }

  original(o: MerchantFeeOverrideDto): string {
    const parts: string[] = [];
    if (o.originalPercentageBps !== null) parts.push(fmtPercent(o.originalPercentageBps));
    if (o.originalFixedAmountMinor !== null) parts.push(fmtMoney(o.originalFixedAmountMinor));
    return parts.join(' + ') || '—';
  }

  openRequest(): void {
    for (const s of [this.merchantId, this.merchantManual, this.planId, this.ruleId, this.effectiveFrom, this.expiresAt, this.reason]) s.set('');
    for (const s of [this.percent, this.fixedEtb, this.minEtb, this.maxEtb]) s.set(null);
    this.version.set(null);
    this.open.set(true);

    this.api.get<PagedResult<AdminMerchantListItemDto>>('admin/merchants', { pageSize: 100 }).subscribe({
      next: r => { this.merchants.set(r.data?.items ?? []); this.merchantsUnavailable.set(false); },
      error: () => this.merchantsUnavailable.set(true)
    });
    this.api.get<FeePlanListItemDto[]>('admin/fees/plans', { status: 'active' }).subscribe({
      next: r => this.plans.set(r.data ?? [])
    });
  }

  pickPlan(id: string): void {
    this.planId.set(id);
    this.version.set(null);
    this.ruleId.set('');
    if (!id) return;
    this.api.get<FeePlanDto>(`admin/fees/plans/${id}`).subscribe({
      next: r => {
        const active = r.data?.versions.filter(v => v.status === 'active').sort((a, b) => b.versionNumber - a.versionNumber)[0];
        if (!active) { this.toast.error('This plan has no active version.'); return; }
        this.api.get<FeePlanVersionDto>(`admin/fees/versions/${active.id}`).subscribe({
          next: vr => { this.version.set(vr.data); this.ruleId.set(vr.data?.rules[0]?.id ?? ''); }
        });
      }
    });
  }

  request(): void {
    if (!this.canRequest() || this.busy()) return;
    const merchant = this.merchants().find(m => m.id === this.chosenMerchantId());
    const blank = (v: unknown) => v === null || v === undefined || String(v) === '';
    const body = {
      merchantId: this.chosenMerchantId(),
      merchantName: merchant?.tradingName || merchant?.name || null,
      feeRuleId: this.ruleId(),
      overridePercentageBps: blank(this.percent()) ? null : percentToBps(this.percent()),
      overrideFixedAmountMinor: blank(this.fixedEtb()) ? null : etbToMinor(this.fixedEtb()),
      overrideMinFeeMinor: blank(this.minEtb()) ? null : etbToMinor(this.minEtb()),
      overrideMaxFeeMinor: blank(this.maxEtb()) ? null : etbToMinor(this.maxEtb()),
      reason: this.reason().trim(),
      effectiveFromUtc: localInputToIso(this.effectiveFrom()),
      expiresAtUtc: localInputToIso(this.expiresAt())
    };
    this.busy.set(true);
    this.api.post<ApprovalDto>('admin/fees/overrides', body).subscribe({
      next: r => {
        this.busy.set(false);
        this.open.set(false);
        this.toast.success('Override requested. It applies only after independent approval.');
        if (r.data) this.router.navigate(['/approvals', r.data.id]);
      },
      error: e => { this.busy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  revoke(reason: string): void {
    const o = this.revoking();
    if (!o) return;
    this.busy.set(true);
    this.api.post<MerchantFeeOverrideDto>(`admin/fees/overrides/${o.id}/revoke`, { reason }).subscribe({
      next: () => { this.busy.set(false); this.revoking.set(null); this.toast.success('Override revoked. The plan rate applies again.'); this.load(); },
      error: e => { this.busy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }
}
