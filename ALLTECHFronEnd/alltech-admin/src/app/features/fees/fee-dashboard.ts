import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ApiService } from '../../core/services/api.service';
import { FeeDashboardDto, FeePlanDto, FeePlanListItemDto, FeePlanVersionDto } from '../../shared/models/fees';
import { actionLabel } from '../approvals/approval-format';
import { ESTIMATE_NOTE,  estimateFee, etbToMinor, fmtDate, fmtMoney, ruleScope, ruleSummary, shortId } from './fee-format';

@Component({
  selector: 'app-fee-dashboard',
  standalone: true,
  imports: [FormsModule, RouterLink],
  template: `
    <div class="page-head">
      <div>
        <div class="breadcrumb"><span>Financial Configuration</span><span>›</span><span>Fee Management Dashboard</span></div>
        <h1>Fee management</h1>
        <p>Pricing configuration at a glance. Fee revenue and provider costs come from Payment's reports, not from this page.</p>
      </div>
      <a class="btn btn-primary btn-sm" routerLink="/fees/plans">Fee plans</a>
    </div>


    @if (error()) { <div class="alert-box">{{ error() }}</div> }

    @if (data(); as d) {
      <div class="stat-grid">
        <a class="stat-card" routerLink="/fees/plans"><p class="stat-label">Fee plans</p><p class="stat-value">{{ d.totalPlans }}</p></a>
        <a class="stat-card" routerLink="/fees/plans"><p class="stat-label">Active plans</p><p class="stat-value">{{ d.activePlans }}</p></a>
        <a class="stat-card" routerLink="/fees/versions"><p class="stat-label">Draft versions</p><p class="stat-value">{{ d.draftVersions }}</p></a>
        <a class="stat-card" routerLink="/fees/approvals"><p class="stat-label">Pending approvals</p><p class="stat-value">{{ d.pendingFeeApprovals }}</p></a>
        <a class="stat-card" routerLink="/fees/versions"><p class="stat-label">Scheduled changes</p><p class="stat-value">{{ d.scheduledVersions }}</p></a>
        <a class="stat-card" routerLink="/fees/overrides"><p class="stat-label">Active overrides</p><p class="stat-value">{{ d.activeOverrides }}</p></a>
        <a class="stat-card" routerLink="/fees/providers"><p class="stat-label">Provider schedules</p><p class="stat-value">{{ d.activeProviderSchedules }}</p></a>
      </div>

      <div class="two-col">
        <div>
          <div class="panel">
            <div class="panel-head"><h3>Pending pricing approvals</h3><a class="panel-note" routerLink="/fees/approvals">Open queue</a></div>
            <div class="panel-body" style="padding-top: 0">
              <ul class="list-plain">
                @for (a of d.pendingApprovals; track a.approvalId) {
                  <li>
                    <span><a class="link" [routerLink]="['/approvals', a.approvalId]">{{ actionLabel(a.actionType) }}</a>
                      <span class="cell-sub">{{ a.reason }}</span></span>
                    <span class="muted">expires {{ fmtDate(a.expiresAtUtc) }}</span>
                  </li>
                } @empty { <li class="muted">Nothing waiting for approval.</li> }
              </ul>
            </div>
          </div>

          <div class="panel">
            <div class="panel-head"><h3>Recent fee changes</h3><a class="panel-note" routerLink="/fees/audit">Full audit</a></div>
            <div class="table-wrap">
              <table>
                <thead><tr><th>When</th><th>Staff</th><th>Action</th><th>Entity</th></tr></thead>
                <tbody>
                  @for (e of d.recentChanges; track e.id) {
                    <tr>
                      <td class="muted">{{ fmtDate(e.occurredAtUtc) }}</td>
                      <td>{{ e.actorName || (e.actorType === 'system' ? 'System' : shortId(e.actorId)) }}</td>
                      <td class="mono">{{ e.action }}</td>
                      <td>{{ e.entityType }} {{ shortId(e.entityId) }}</td>
                    </tr>
                  } @empty { <tr><td colspan="4" class="muted">No fee changes recorded yet.</td></tr> }
                </tbody>
              </table>
            </div>
          </div>
        </div>

        <div>
          <div class="panel">
            <div class="panel-head"><h3>Upcoming activations</h3></div>
            <div class="panel-body" style="padding-top: 0">
              <ul class="list-plain">
                @for (u of d.upcoming; track u.id) {
                  <li>
                    @if (u.feePlanId) { <a class="link" [routerLink]="['/fees/plans', u.feePlanId]" [queryParams]="{ tab: 'versions' }">{{ u.label }}</a> }
                    @else { <a class="link" routerLink="/fees/providers">{{ u.label }}</a> }
                    <span class="muted">{{ fmtDate(u.effectiveFromUtc) }}</span>
                  </li>
                } @empty { <li class="muted">No scheduled pricing changes.</li> }
              </ul>
            </div>
          </div>

          <div class="panel">
            <div class="panel-head"><h3>Overrides expiring in 30 days</h3></div>
            <div class="panel-body" style="padding-top: 0">
              <ul class="list-plain">
                @for (o of d.expiringOverrides; track o.id) {
                  <li><span>{{ o.merchantName || shortId(o.merchantId) }} <span class="cell-sub">{{ o.ruleName }}</span></span>
                    <span class="muted">{{ fmtDate(o.expiresAtUtc) }}</span></li>
                } @empty { <li class="muted">None.</li> }
              </ul>
            </div>
          </div>

          <div class="panel">
            <div class="panel-head"><h3>Fee calculator</h3></div>
            <div class="panel-body" style="padding-top: 0">
              <div class="field">
                <label for="c-plan">Plan</label>
                <select id="c-plan" [ngModel]="calcPlanId()" (ngModelChange)="pickPlan($event)">
                  <option value="">Choose a plan</option>
                  @for (p of plans(); track p.id) { <option [value]="p.id">{{ p.name }}</option> }
                </select>
              </div>
              @if (calcVersion(); as v) {
                <div class="field">
                  <label for="c-rule">Rule (V{{ v.versionNumber }})</label>
                  <select id="c-rule" [ngModel]="calcRuleId()" (ngModelChange)="calcRuleId.set($event)">
                    @for (r of v.rules; track r.id) { <option [value]="r.id">{{ r.name }} · {{ ruleScope(r) }}</option> }
                  </select>
                </div>
                <div class="field">
                  <label for="c-amount">Transaction amount ({{ calcRule()?.currency || 'ETB' }})</label>
                  <input id="c-amount" type="number" min="0" [ngModel]="calcAmount()" (ngModelChange)="calcAmount.set($event)" />
                </div>
                @if (calcRule(); as r) {
                  <p class="calc-result">{{ fmtMoney(calcFee(), r.currency) }}</p>
                  <p class="panel-note" style="margin: 0">{{ ruleSummary(r) }} · net {{ fmtMoney(calcNet(), r.currency) }}</p>
                  <p class="panel-note">{{ estimateNote }}</p>
                }
              } @else if (calcPlanId() && !calcLoading()) {
                <p class="hint">This plan has no active version yet.</p>
              }
            </div>
          </div>
        </div>
      </div>
    } @else if (!error()) {
      <div class="loading-row"><span class="spinner"></span> Loading…</div>
    }
  `,
  styleUrl: './fees.scss'
})
export class FeeDashboard implements OnInit {
  private readonly api = inject(ApiService);

  readonly data = signal<FeeDashboardDto | null>(null);
  readonly error = signal<string | null>(null);
  readonly plans = signal<FeePlanListItemDto[]>([]);

  readonly calcPlanId = signal('');
  readonly calcVersion = signal<FeePlanVersionDto | null>(null);
  readonly calcLoading = signal(false);
  readonly calcRuleId = signal('');
  readonly calcAmount = signal<number>(1000);

  readonly calcRule = computed(() => this.calcVersion()?.rules.find(r => r.id === this.calcRuleId()) ?? null);
  readonly calcFee = computed(() => {
    const r = this.calcRule();
    return r ? estimateFee(r, etbToMinor(this.calcAmount()) ?? 0) : 0;
  });
  readonly calcNet = computed(() => (etbToMinor(this.calcAmount()) ?? 0) - this.calcFee());

 
  readonly estimateNote = ESTIMATE_NOTE;
  readonly fmtDate = fmtDate;
  readonly fmtMoney = fmtMoney;
  readonly ruleSummary = ruleSummary;
  readonly ruleScope = ruleScope;
  readonly shortId = shortId;
  readonly actionLabel = actionLabel;

  ngOnInit(): void {
    this.api.get<FeeDashboardDto>('admin/fees/dashboard').subscribe({
      next: r => this.data.set(r.data),
      error: e => this.error.set(ApiService.errorMessage(e))
    });
    this.api.get<FeePlanListItemDto[]>('admin/fees/plans', { status: 'active' }).subscribe({
      next: r => this.plans.set(r.data ?? [])
    });
  }

  pickPlan(id: string): void {
    this.calcPlanId.set(id);
    this.calcVersion.set(null);
    this.calcRuleId.set('');
    if (!id) return;
    this.calcLoading.set(true);
    this.api.get<FeePlanDto>(`admin/fees/plans/${id}`).subscribe({
      next: r => {
        const active = r.data?.versions.filter(v => v.status === 'active').sort((a, b) => b.versionNumber - a.versionNumber)[0];
        if (!active) { this.calcLoading.set(false); return; }
        this.api.get<FeePlanVersionDto>(`admin/fees/versions/${active.id}`).subscribe({
          next: vr => {
            this.calcVersion.set(vr.data);
            this.calcRuleId.set(vr.data?.rules[0]?.id ?? '');
            this.calcLoading.set(false);
          },
          error: () => this.calcLoading.set(false)
        });
      },
      error: () => this.calcLoading.set(false)
    });
  }
}
