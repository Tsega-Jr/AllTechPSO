import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, of } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { MerchantNameCache } from '../../core/services/merchant-names.service';
import { ToastService } from '../../core/services/toast.service';
import { OwnerUnavailable } from '../../shared/components/owner-unavailable/owner-unavailable';
import { ApprovalDto } from '../../shared/models/approval';
import { AdminDisputeDto, AdminFinancialSummaryDto, AdminRiskAlertDto, PaymentRiskRuleDto } from '../../shared/models/payment';
import { FeeReasonDialog } from '../fees/fee-reason-dialog';
import { approvalLabel, approvalTone, day, humanize, shortId, when } from '../finance/finance-format';
import { PagedQuery } from '../finance/finance-pages';
import { FinBadge, FinPager } from '../finance/finance-ui';
import { RiskRuleDialog } from './risk-rule-dialog';
import { RISK_PROPOSE_PERMISSION, RiskService, describeConditions } from './risk.service';

type RiskTab = 'rules' | 'alerts' | 'investigations';

/**
 * Risk rules, screening alerts and investigations, all read from Payment (which owns and
 * enforces them). Rule changes are raised as Admin approvals that the outbox sends to Payment,
 * and are only offered once Payment has released its risk-rule commands.
 */
@Component({
  selector: 'app-risk',
  standalone: true,
  imports: [RouterLink, OwnerUnavailable, FinBadge, FinPager, FeeReasonDialog, RiskRuleDialog],
  templateUrl: './risk.html',
  styleUrls: ['../finance/finance.scss', './risk.scss']
})
export class Risk implements OnInit {
  private readonly risk = inject(RiskService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  readonly merchants = inject(MerchantNameCache);

  readonly humanize = humanize;
  readonly shortId = shortId;
  readonly when = when;
  readonly day = day;
  readonly approvalLabel = approvalLabel;
  readonly approvalTone = approvalTone;
  readonly describe = describeConditions;

  readonly tab = signal<RiskTab>('rules');

  readonly summary = signal<AdminFinancialSummaryDto | null>(null);
  readonly rules = signal<PaymentRiskRuleDto[]>([]);
  readonly rulesLoading = signal(false);
  readonly rulesLoaded = signal(false);
  readonly rulesError = signal<string | null>(null);
  readonly rulesUnavailable = signal(false);

  /** Null until known; false also when Admin could not be asked. */
  readonly commandsEnabled = signal<boolean | null>(null);
  /** Risk-rule approvals per rule id, newest first. */
  readonly approvals = signal<Record<string, ApprovalDto[]>>({});
  readonly pendingCreations = signal<ApprovalDto[]>([]);

  readonly editing = signal<PaymentRiskRuleDto | 'new' | null>(null);
  readonly toggling = signal<PaymentRiskRuleDto | null>(null);
  readonly submitting = signal(false);

  readonly canPropose = computed(() => this.auth.hasPermission(RISK_PROPOSE_PERMISSION));
  readonly actionsOpen = computed(() => this.canPropose() && this.commandsEnabled() === true);

  readonly alerts = new PagedQuery<AdminRiskAlertDto>((page, size) => this.risk.alerts(page, size));
  readonly investigations = new PagedQuery<AdminDisputeDto>(
    (page, size) => this.risk.investigations(page, size),
    rows => this.merchants.load(rows.map(r => r.merchantId)).subscribe());

  ngOnInit(): void {
    const tab = this.route.snapshot.queryParamMap.get('tab');
    this.show(tab === 'alerts' || tab === 'investigations' ? tab : 'rules', false);
    this.risk.summary().pipe(catchError(() => of(null))).subscribe(r => this.summary.set(r?.data ?? null));
    this.risk.capabilities().subscribe({
      next: r => this.commandsEnabled.set(r.data?.paymentCommandsEnabled === true),
      error: () => this.commandsEnabled.set(false)
    });
  }

  show(tab: RiskTab, updateUrl = true): void {
    this.tab.set(tab);
    if (tab === 'rules' && !this.rulesLoaded()) this.loadRules();
    if (tab === 'alerts' && !this.alerts.loaded()) this.alerts.load();
    if (tab === 'investigations' && !this.investigations.loaded()) this.investigations.load();
    if (updateUrl)
      this.router.navigate([], { relativeTo: this.route, queryParams: { tab }, queryParamsHandling: 'merge', replaceUrl: true });
  }

  loadRules(): void {
    this.rulesLoading.set(true);
    this.rulesError.set(null);
    this.rulesUnavailable.set(false);
    this.risk.rules().subscribe({
      next: r => {
        const rules = r.data ?? [];
        this.rules.set(rules);
        this.rulesLoading.set(false);
        this.rulesLoaded.set(true);
        this.merchants.load(rules.map(x => x.merchantId).filter((id): id is string => !!id)).subscribe();
        this.refreshApprovals(rules.map(x => x.id));
      },
      error: e => {
        this.rules.set([]);
        this.rulesLoading.set(false);
        this.rulesLoaded.set(true);
        if (ApiService.isOwnerUnavailable(e)) this.rulesUnavailable.set(true);
        else this.rulesError.set(ApiService.errorMessage(e));
      }
    });
  }

  count(key: string): string {
    const v = this.summary()?.byStatus?.[key];
    return v === undefined ? '—' : String(v);
  }

  scope(r: PaymentRiskRuleDto): string {
    return r.merchantId ? this.merchants.name(r.merchantId) : 'All merchants';
  }

  latest(ruleId: string): ApprovalDto | null {
    return this.approvals()[ruleId]?.[0] ?? null;
  }

  /** One open change per rule: Admin refuses a second while the first is pending or being sent. */
  hasOpenChange(ruleId: string): boolean {
    return (this.approvals()[ruleId] ?? []).some(a => a.status === 'pending' || (a.status === 'approved' && a.executionState === 'applying'));
  }

  isActive(r: PaymentRiskRuleDto): boolean {
    return r.status === 'active';
  }

  propose(): void { this.editing.set('new'); }
  edit(r: PaymentRiskRuleDto): void { this.editing.set(r); }
  toggle(r: PaymentRiskRuleDto): void { this.toggling.set(r); }

  editingRule(): PaymentRiskRuleDto | null {
    const e = this.editing();
    return e === 'new' ? null : e;
  }

  onSubmitted(approval: ApprovalDto | null): void {
    const rule = this.editingRule();
    this.editing.set(null);
    if (rule) this.refreshApprovals([rule.id]);
    else this.loadPendingCreations();
    if (approval) this.router.navigate(['/approvals', approval.id]);
  }

  submitToggle(reason: string): void {
    const rule = this.toggling();
    if (!rule) return;
    const status = this.isActive(rule) ? 'disabled' : 'active';
    this.submitting.set(true);
    this.risk.proposeStatus(rule, status, reason).subscribe({
      next: () => {
        this.submitting.set(false);
        this.toggling.set(null);
        this.toast.success(`Submitted for approval. Payment ${status === 'active' ? 'enables' : 'disables'} the rule only after another person approves.`,
          'Approval requested');
        this.refreshApprovals([rule.id]);
      },
      error: e => {
        this.submitting.set(false);
        this.toast.error(ApiService.errorMessage(e));
      }
    });
  }

  toggleTitle(r: PaymentRiskRuleDto): string {
    return this.isActive(r) ? `Request disabling "${r.name}"` : `Request enabling "${r.name}"`;
  }

  toggleMessage(r: PaymentRiskRuleDto): string {
    return this.isActive(r)
      ? 'Once approved, Payment stops applying this rule to new payments. Payments it would have caught will go through.'
      : 'Once approved, Payment applies this rule to new payments again.';
  }

  private refreshApprovals(ids: string[]): void {
    this.loadPendingCreations();
    if (!ids.length) return;
    // Staff without approval access still see the rules, just without approval state.
    this.risk.approvalsFor(ids).pipe(catchError(() => of({} as Record<string, ApprovalDto[]>))).subscribe(map =>
      this.approvals.update(current => {
        const next = { ...current };
        for (const id of ids) next[id] = map[id] ?? [];
        return next;
      }));
  }

  private loadPendingCreations(): void {
    if (!this.canPropose()) return;
    this.risk.pendingCreations().pipe(catchError(() => of([] as ApprovalDto[]))).subscribe(list => this.pendingCreations.set(list));
  }

  proposedName(a: ApprovalDto): string {
    try { return JSON.parse(a.proposalJson)?.name ?? 'Unnamed rule'; } catch { return 'Unnamed rule'; }
  }
}
