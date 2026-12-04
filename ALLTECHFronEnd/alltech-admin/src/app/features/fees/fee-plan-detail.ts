import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import Swal from 'sweetalert2';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { OwnerUnavailable } from '../../shared/components/owner-unavailable/owner-unavailable';
import { ApprovalDto, PagedApprovals } from '../../shared/models/approval';
import {
  FeeAuditLogDto, FeePlanDto, FeePlanVersionDto, FeePlanVersionSummaryDto, FeeRuleDto,
  FeeVersionComparisonDto, Paged, SubmitFeeVersionRequest, UpdateFeePlanRequest, UpsertFeeRuleRequest
} from '../../shared/models/fees';
import { actionLabel, prettyJson } from '../approvals/approval-format';
import {
  FEE_ASSIGNMENTS_VIEW, FEE_EDIT, FEE_SUBMIT,  fmtDate, fmtMoney, fmtPercent, humanize,
  isoToLocalInput, localInputToIso, pillStatus, ruleScope, ruleSummary, shortId
} from './fee-format';
import { FeeReasonDialog } from './fee-reason-dialog';
import { FeeRuleEditor } from './fee-rule-editor';

export type PlanTab = 'overview' | 'rules' | 'versions' | 'assignments' | 'approvals' | 'audit';
type ReasonAction = 'suspend' | 'reinstate' | 'archive' | 'retire';
const PLAN_STATUS_ACTIONS = ['fee.plan.suspend', 'fee.plan.reinstate'];

@Component({
  selector: 'app-fee-plan-detail',
  standalone: true,
  imports: [FormsModule, RouterLink, FeeRuleEditor, FeeReasonDialog, OwnerUnavailable],
  templateUrl: './fee-plan-detail.html',
  styleUrl: './fees.scss'
})
export class FeePlanDetail implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  readonly canEdit = FEE_EDIT.some(p => this.auth.hasPermission(p));
  readonly canSubmit = FEE_SUBMIT.some(p => this.auth.hasPermission(p));
  readonly canSeeAssignments = FEE_ASSIGNMENTS_VIEW.some(p => this.auth.hasPermission(p));

  readonly tabs: { key: PlanTab; label: string }[] = [
    { key: 'overview', label: 'Overview' },
    { key: 'rules', label: 'Fee Rules' },
    { key: 'versions', label: 'Version History' },
    { key: 'assignments', label: 'Merchant Assignments' },
    { key: 'approvals', label: 'Approval History' },
    { key: 'audit', label: 'Audit History' }
  ];

  readonly planId = signal('');
  readonly plan = signal<FeePlanDto | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly tab = signal<PlanTab>('overview');
  readonly busy = signal(false);

  // Versions & rules
  readonly selectedVersionId = signal<string | null>(null);
  readonly version = signal<FeePlanVersionDto | null>(null);
  readonly versionLoading = signal(false);
  readonly activeVersions = signal<FeePlanVersionDto[]>([]);
  readonly editingRule = signal<FeeRuleDto | null | undefined>(undefined); // undefined = closed, null = new
  readonly draftSummary = signal('');
  readonly draftEffective = signal('');

  // Modals
  readonly submitOpen = signal(false);
  readonly submitReason = signal('');
  readonly submitEffective = signal('');
  readonly newVersionOpen = signal(false);
  readonly newVersionBase = signal('');
  readonly newVersionSummary = signal('');
  readonly reasonAction = signal<{ action: ReasonAction; versionId?: string } | null>(null);
  readonly editOpen = signal(false);
  readonly editName = signal('');
  readonly editDescription = signal('');
  readonly editCurrencies = signal('');
  readonly editCategories = signal('');
  readonly editNotes = signal('');

  // Compare
  readonly compareFrom = signal('');
  readonly compareTo = signal('');
  readonly comparison = signal<FeeVersionComparisonDto | null>(null);

  // Assignments / approvals / audit
  readonly assignments = signal<unknown[] | null>(null);
  readonly assignmentsUnavailable = signal(false);
  readonly assignmentsError = signal<string | null>(null);
  readonly approvals = signal<ApprovalDto[] | null>(null);
  /** A pending suspend/reactivate request for this plan, if any. */
  readonly pendingStatusChange = signal<ApprovalDto | null>(null);
  readonly audit = signal<FeeAuditLogDto[] | null>(null);
  readonly expandedAudit = signal<string | null>(null);

  readonly versions = computed(() => this.plan()?.versions ?? []);
  readonly draft = computed(() => this.versions().find(v => v.status === 'draft') ?? null);
  readonly openVersion = computed(() => this.versions().find(v => v.status === 'draft' || v.status === 'pending_approval') ?? null);
  readonly isDraft = computed(() => this.version()?.status === 'draft');
  readonly hasLiveVersions = computed(() => this.versions().some(v => ['active', 'scheduled', 'pending_approval'].includes(v.status)));

 
  readonly fmtDate = fmtDate;
  readonly fmtMoney = fmtMoney;
  readonly fmtPercent = fmtPercent;
  readonly humanize = humanize;
  readonly pillStatus = pillStatus;
  readonly ruleSummary = ruleSummary;
  readonly ruleScope = ruleScope;
  readonly shortId = shortId;
  readonly actionLabel = actionLabel;
  readonly prettyJson = prettyJson;

  ngOnInit(): void {
    this.planId.set(this.route.snapshot.paramMap.get('id') ?? '');
    const tab = this.route.snapshot.queryParamMap.get('tab') as PlanTab | null;
    if (tab && this.tabs.some(t => t.key === tab)) this.tab.set(tab);
    this.loadPlan();
  }

  // ── Loading ────────────────────────────────────────────────────────────────

  loadPlan(selectVersionId?: string): void {
    this.loading.set(this.plan() === null);
    this.api.get<FeePlanDto>(`admin/fees/plans/${this.planId()}`).subscribe({
      next: r => {
        const plan = r.data!;
        this.plan.set(plan);
        this.loading.set(false);
        this.error.set(null);
        const pick = selectVersionId
          ?? (plan.versions.some(v => v.id === this.selectedVersionId()) ? this.selectedVersionId() : null)
          ?? plan.versions.find(v => v.status === 'draft')?.id
          ?? plan.versions[0]?.id
          ?? null;
        if (pick) this.selectVersion(pick);
        this.loadActiveVersions(plan.versions);
        this.loadPendingStatusChange();
        this.loadTabData();
      },
      error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); }
    });
  }

  selectVersion(id: string): void {
    this.selectedVersionId.set(id);
    this.versionLoading.set(true);
    this.api.get<FeePlanVersionDto>(`admin/fees/versions/${id}`).subscribe({
      next: r => {
        this.version.set(r.data);
        this.draftSummary.set(r.data?.changeSummary ?? '');
        this.draftEffective.set(isoToLocalInput(r.data?.effectiveFromUtc));
        this.versionLoading.set(false);
      },
      error: e => { this.versionLoading.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  private loadActiveVersions(all: FeePlanVersionSummaryDto[]): void {
    const live = all.filter(v => v.status === 'active' || v.status === 'scheduled');
    this.activeVersions.set([]);
    for (const v of live) {
      this.api.get<FeePlanVersionDto>(`admin/fees/versions/${v.id}`).subscribe({
        next: r => { if (r.data) this.activeVersions.update(list => [...list, r.data!].sort((a, b) => b.versionNumber - a.versionNumber)); }
      });
    }
  }

  setTab(tab: PlanTab): void {
    this.tab.set(tab);
    this.router.navigate([], { relativeTo: this.route, queryParams: { tab }, replaceUrl: true });
    this.loadTabData();
  }

  private loadTabData(): void {
    switch (this.tab()) {
      case 'assignments': this.loadAssignments(); break;
      case 'approvals': this.loadApprovals(); break;
      case 'audit': this.loadAudit(); break;
    }
  }

  loadAssignments(): void {
    if (!this.canSeeAssignments) return;
    this.assignments.set(null);
    this.assignmentsUnavailable.set(false);
    this.assignmentsError.set(null);
    this.api.get<unknown>('admin/fees/assignments', { feePlanId: this.planId(), pageSize: 100 }).subscribe({
      next: r => this.assignments.set(extractItems(r.data)),
      error: e => {
        if (ApiService.isOwnerUnavailable(e)) this.assignmentsUnavailable.set(true);
        else this.assignmentsError.set(ApiService.errorMessage(e));
      }
    });
  }

  private loadPendingStatusChange(): void {
    this.api.get<PagedApprovals>('admin/approvals', { actionTypePrefix: 'fee.plan', status: 'pending', pageSize: 100 }).subscribe({
      next: r => this.pendingStatusChange.set(
        (r.data?.items ?? []).find(a => a.targetEntityId === this.planId() && PLAN_STATUS_ACTIONS.includes(a.actionType)) ?? null),
      error: () => this.pendingStatusChange.set(null)
    });
  }

  loadApprovals(): void {
    const ids = new Set([this.planId(), ...this.versions().map(v => v.id)]);
    this.api.get<PagedApprovals>('admin/approvals', { actionTypePrefix: 'fee.plan', pageSize: 100 }).subscribe({
      next: r => this.approvals.set((r.data?.items ?? []).filter(a => a.targetEntityId && ids.has(a.targetEntityId))),
      error: e => { this.approvals.set([]); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  loadAudit(): void {
    const ids = [this.planId(), ...this.versions().map(v => v.id), ...(this.version()?.rules.map(r => r.id) ?? [])];
    this.api.get<Paged<FeeAuditLogDto>>('admin/fees/audit', { entityIds: ids.join(','), pageSize: 100 }).subscribe({
      next: r => this.audit.set(r.data?.items ?? []),
      error: e => { this.audit.set([]); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  // ── Plan actions ───────────────────────────────────────────────────────────

  openEdit(): void {
    const p = this.plan();
    if (!p) return;
    this.editName.set(p.name);
    this.editDescription.set(p.description ?? '');
    this.editCurrencies.set(p.supportedCurrencies.join(', '));
    this.editCategories.set(p.merchantCategories.join(', '));
    this.editNotes.set(p.internalNotes ?? '');
    this.editOpen.set(true);
  }

  saveEdit(): void {
    const list = (v: string) => v.split(',').map(s => s.trim()).filter(Boolean);
    const body: UpdateFeePlanRequest = {
      name: this.editName().trim(),
      description: this.editDescription().trim() || null,
      supportedCurrencies: list(this.editCurrencies()),
      merchantCategories: list(this.editCategories()),
      internalNotes: this.editNotes().trim() || null
    };
    this.run(this.api.put<FeePlanDto>(`admin/fees/plans/${this.planId()}`, body), 'Plan details saved.', () => this.editOpen.set(false));
  }

  confirmReason(reason: string): void {
    const a = this.reasonAction();
    if (!a) return;
    const body = { reason };
    const done = () => this.reasonAction.set(null);
    switch (a.action) {
      case 'suspend':
        this.run(this.api.post(`admin/fees/plans/${this.planId()}/suspend`, body), 'Suspension submitted for approval. The plan stays active until it is approved.', done);
        break;
      case 'reinstate':
        this.run(this.api.post(`admin/fees/plans/${this.planId()}/reinstate`, body), 'Reactivation submitted for approval. The plan stays suspended until it is approved.', done);
        break;
      case 'archive':
        this.run(this.api.post(`admin/fees/plans/${this.planId()}/archive`, body), 'Plan archived.', done);
        break;
      case 'retire':
        this.run(this.api.post(`admin/fees/versions/${a.versionId}/retire`, body), 'Version retired.', done);
        break;
    }
  }

  reasonTitle(a: ReasonAction): string {
    switch (a) {
      case 'suspend': return 'Request plan suspension';
      case 'reinstate': return 'Request plan reactivation';
      case 'archive': return 'Archive plan';
      default: return 'Retire version';
    }
  }

  reasonMessage(a: ReasonAction): string {
    switch (a) {
      case 'suspend': return 'This creates an approval request. Once a second person approves it, the plan is suspended and no new versions can be submitted. Existing assignments are unchanged.';
      case 'reinstate': return 'This creates an approval request. Once a second person approves it, the plan returns to active and new versions can be submitted again.';
      case 'archive': return 'Archiving is permanent. Only plans with no active, scheduled or pending versions can be archived.';
      default: return 'Merchants still assigned to this version must be moved first. Admin checks with Merchant.Api before retiring.';
    }
  }

  // ── Draft editing ──────────────────────────────────────────────────────────

  saveRule(body: UpsertFeeRuleRequest): void {
    const v = this.version();
    const rule = this.editingRule();
    if (!v) return;
    const call = rule
      ? this.api.put<FeeRuleDto>(`admin/fees/versions/${v.id}/rules/${rule.id}`, body)
      : this.api.post<FeeRuleDto>(`admin/fees/versions/${v.id}/rules`, body);
    this.run(call, rule ? 'Rule updated.' : 'Rule added.', () => this.editingRule.set(undefined), v.id);
  }

  async deleteRule(rule: FeeRuleDto): Promise<void> {
    const v = this.version();
    if (!v) return;
    const ok = await Swal.fire({ title: `Delete "${rule.name}"?`, text: 'The rule is removed from this draft.', icon: 'warning', showCancelButton: true, confirmButtonText: 'Delete' });
    if (!ok.isConfirmed) return;
    this.busy.set(true);
    this.api.delete(`admin/fees/versions/${v.id}/rules/${rule.id}`).subscribe({
      next: () => { this.busy.set(false); this.toast.success('Rule deleted.'); this.loadPlan(v.id); },
      error: e => { this.busy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  saveDraftDetails(): void {
    const v = this.version();
    if (!v) return;
    this.run(this.api.put<FeePlanVersionDto>(`admin/fees/versions/${v.id}`, {
      changeSummary: this.draftSummary().trim() || null,
      effectiveFromUtc: localInputToIso(this.draftEffective()),
      rowVersion: v.rowVersion
    }), 'Draft details saved.', undefined, v.id);
  }

  async discardDraft(): Promise<void> {
    const v = this.version();
    if (!v) return;
    const ok = await Swal.fire({ title: `Discard V${v.versionNumber}?`, text: 'The draft and its rules are deleted.', icon: 'warning', showCancelButton: true, confirmButtonText: 'Discard' });
    if (!ok.isConfirmed) return;
    this.busy.set(true);
    this.api.delete(`admin/fees/versions/${v.id}`).subscribe({
      next: () => { this.busy.set(false); this.toast.success('Draft discarded.'); this.selectedVersionId.set(null); this.version.set(null); this.loadPlan(); },
      error: e => { this.busy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  openSubmit(): void {
    this.submitReason.set('');
    this.submitEffective.set(this.draftEffective());
    this.submitOpen.set(true);
  }

  submit(): void {
    const v = this.version();
    if (!v || this.busy()) return;
    const body: SubmitFeeVersionRequest = {
      reason: this.submitReason().trim(),
      effectiveFromUtc: localInputToIso(this.submitEffective()),
      rowVersion: v.rowVersion
    };
    this.busy.set(true);
    this.api.post<ApprovalDto>(`admin/fees/versions/${v.id}/submit`, body).subscribe({
      next: r => {
        this.busy.set(false);
        this.submitOpen.set(false);
        this.toast.success('Submitted for approval. Pricing is unchanged until another staff member approves.');
        if (r.data) this.router.navigate(['/approvals', r.data.id]);
      },
      error: e => { this.busy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  // ── Versions ───────────────────────────────────────────────────────────────

  openNewVersion(): void {
    const base = this.versions().find(v => v.status === 'active') ?? this.versions()[0];
    this.newVersionBase.set(base?.id ?? '');
    this.newVersionSummary.set('');
    this.newVersionOpen.set(true);
  }

  createVersion(): void {
    this.busy.set(true);
    this.api.post<FeePlanVersionDto>(`admin/fees/plans/${this.planId()}/versions`, {
      basedOnVersionId: this.newVersionBase() || null,
      changeSummary: this.newVersionSummary().trim() || null
    }).subscribe({
      next: r => {
        this.busy.set(false);
        this.newVersionOpen.set(false);
        this.toast.success(`V${r.data?.versionNumber} draft created with the copied rules.`);
        this.tab.set('rules');
        this.router.navigate([], { relativeTo: this.route, queryParams: { tab: 'rules' }, replaceUrl: true });
        this.loadPlan(r.data?.id);
      },
      error: e => { this.busy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  compare(): void {
    if (!this.compareFrom() || !this.compareTo() || this.compareFrom() === this.compareTo()) {
      this.toast.error('Pick two different versions to compare.');
      return;
    }
    this.api.get<FeeVersionComparisonDto>(`admin/fees/plans/${this.planId()}/compare`, {
      from: this.compareFrom(), to: this.compareTo()
    }).subscribe({
      next: r => this.comparison.set(r.data),
      error: e => this.toast.error(ApiService.errorMessage(e))
    });
  }

  startCompare(v: FeePlanVersionSummaryDto): void {
    const previous = this.versions().find(x => x.versionNumber < v.versionNumber);
    this.compareFrom.set(previous?.id ?? '');
    this.compareTo.set(v.id);
    if (previous) this.compare();
  }

  diffCell(row: { from: FeeRuleDto | null; to: FeeRuleDto | null }, side: 'from' | 'to'): string {
    const r = row[side];
    return r ? ruleSummary(r) : '—';
  }

  openVersionRules(v: FeePlanVersionSummaryDto): void {
    this.setTab('rules');
    this.selectVersion(v.id);
  }

  // ── Helpers ────────────────────────────────────────────────────────────────

  versionBanner(v: FeePlanVersionDto): { tone: string; text: string } {
    switch (v.status) {
      case 'draft': return { tone: '', text: 'Draft. Edit rules freely, then submit for approval. Nothing is charged from a draft.' };
      case 'pending_approval': return { tone: 'warn', text: 'Waiting for approval. The version is locked; reject or request changes to edit it again.' };
      case 'scheduled': return { tone: 'warn', text: `Approved and scheduled for ${fmtDate(v.effectiveFromUtc)}. Read-only. Create a new version to change pricing.` };
      case 'active': return { tone: 'good', text: 'Active. Read-only; create a new version to change pricing.' };
      default: return { tone: '', text: `${humanize(v.status)}. Read-only.` };
    }
  }

  assignmentField(item: unknown, ...keys: string[]): string {
    const o = item as Record<string, unknown>;
    for (const k of keys) if (o && o[k] !== undefined && o[k] !== null) return String(o[k]);
    return '—';
  }

  private run(call: import('rxjs').Observable<unknown>, message: string, after?: () => void, reselect?: string): void {
    this.busy.set(true);
    call.subscribe({
      next: () => { this.busy.set(false); this.toast.success(message); after?.(); this.loadPlan(reselect); },
      error: e => { this.busy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }
}

/** Accepts a bare array or a paged { items } payload from Merchant.Api. */
export function extractItems(data: unknown): unknown[] {
  if (Array.isArray(data)) return data;
  const items = (data as { items?: unknown })?.items;
  return Array.isArray(items) ? items : [];
}
