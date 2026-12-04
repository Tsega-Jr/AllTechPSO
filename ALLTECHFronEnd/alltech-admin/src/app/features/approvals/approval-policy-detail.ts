import { Component, DestroyRef, OnInit, computed, effect, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { PermissionCatalog } from '../../core/services/permission-catalog.service';
import { ToastService } from '../../core/services/toast.service';
import { ApprovalDto, ApprovalPolicyDto, ApproverCapacityDto, ProposePolicyChangeRequest } from '../../shared/models/approval';
import { actionLabel, fmtAmount, fmtDate, shortId } from './approval-format';

/** Frozen with Merchant Configuration; its policy cannot be changed yet. */
const FROZEN_ACTION = 'merchant.settings.increase_limit';
const MIN_APPROVERS = 1;
const MAX_APPROVERS = 5;

@Component({
  selector: 'app-approval-policy-detail',
  standalone: true,
  imports: [FormsModule, RouterLink],
  templateUrl: './approval-policy-detail.html',
  styleUrl: './approvals.scss'
})
export class ApprovalPolicyDetail implements OnInit {
  private readonly api   = inject(ApiService);
  private readonly auth  = inject(AuthService);
  private readonly toast = inject(ToastService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  readonly policy  = signal<ApprovalPolicyDto | null>(null);
  readonly loading = signal(true);
  readonly error   = signal<string | null>(null);
  readonly editing = signal(false);
  readonly busy    = signal(false);

  readonly canPropose = this.auth.hasPermission('configuration.edit');

  // Form fields
  readonly proposer  = signal('');
  readonly approver  = signal('');
  readonly required  = signal(1);
  readonly threshold = signal<number | null>(null);
  readonly expiry    = signal(72);
  readonly stepUp    = signal(false);
  readonly sameRole  = signal(false);
  readonly active    = signal(true);
  readonly reason    = signal('');

  readonly catalog = inject(PermissionCatalog);
  readonly catalogReady = computed(() => this.catalog.state() === 'ok');
  readonly proposerKnown = computed(() => this.catalog.has(this.proposer()));
  readonly approverKnown = computed(() => this.catalog.has(this.approver()));
  /** With the catalog loaded, only codes it contains can be submitted; without it the server checks the format. */
  readonly codesValid = computed(() => !this.catalogReady() || (this.proposerKnown() && this.approverKnown()));
  // Live check of who could approve under the proposed values (the server repeats it on submit).
  readonly capacity = signal<ApproverCapacityDto | null>(null);
  readonly capacityLoading = signal(false);
  readonly capacityError = signal<string | null>(null);
  /** Hard failures the server would reject anyway. "unverified" still lets the user submit. */
  readonly capacityBlocks = computed(() => {
    const v = this.capacity()?.verdict;
    return v === 'blocked' || v === 'unknown_permission';
  });
  readonly capacityTone = computed(() => {
    switch (this.capacity()?.verdict) {
      case 'ok': return 'good';
      case 'blocked':
      case 'unknown_permission': return 'danger';
      default: return 'warn';
    }
  });
  readonly capacitySummary = computed(() => {
    const c = this.capacity();
    if (!c || c.verdict !== 'ok') return null;
    const plural = (n: number, word: string) => `${n} ${word}${n === 1 ? '' : 's'}`;
    return `${plural(c.approverCount, 'active staff member')} can approve. Every requester has at least ${plural(c.minEligibleApprovers, 'eligible approver')} (${c.requiredApprovals} needed).`;
  });

  /** Maker-checker: at least one approver, at most five (same bounds as the server). */
  readonly requiredValid = computed(() => {
    const n = Number(this.required());
    return Number.isInteger(n) && n >= MIN_APPROVERS && n <= MAX_APPROVERS;
  });

  readonly canSubmit = computed(() =>
    !this.busy() && this.reason().trim().length >= 5 && this.requiredValid() && this.codesValid() && !this.capacityBlocks());

  private capacitySub?: Subscription;

  private readonly capacityWatch = effect(onCleanup => {
    const p = this.policy();
    const editing = this.editing();
    const active = this.active();
    const proposer = this.proposer().trim();
    const approver = this.approver().trim();
    const required = Number(this.required());
    const sameRole = this.sameRole();
    const rawThreshold = this.threshold() as unknown;

    if (!p || !editing || !active || !proposer || !approver || !Number.isInteger(required) || required < MIN_APPROVERS) {
      this.capacitySub?.unsubscribe();
      this.capacity.set(null);
      this.capacityError.set(null);
      this.capacityLoading.set(false);
      return;
    }

    const threshold = rawThreshold === null || rawThreshold === '' || rawThreshold === undefined
      ? undefined : Number(rawThreshold);

    const timer = setTimeout(() => {
      this.capacitySub?.unsubscribe();
      this.capacityLoading.set(true);
      this.capacityError.set(null);
      this.capacitySub = this.api.get<ApproverCapacityDto>(
        `admin/approval-policies/${encodeURIComponent(p.actionType)}/approver-capacity`,
        { proposer, approver, required, forbiddenSameRole: sameRole, threshold }
      ).subscribe({
        next: r => { this.capacity.set(r.data); this.capacityLoading.set(false); },
        error: e => { this.capacity.set(null); this.capacityError.set(ApiService.errorMessage(e)); this.capacityLoading.set(false); }
      });
    }, 300);
    onCleanup(() => clearTimeout(timer));
  });

  readonly actionLabel = actionLabel;
  readonly fmtAmount = fmtAmount;
  readonly fmtDate = fmtDate;
  readonly shortId = shortId;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.capacitySub?.unsubscribe());
  }

  ngOnInit(): void {
    this.catalog.load();
    this.load();
  }

  /** Description of a permission code, or the code when the catalog does not know it. */
  permLabel(code: string | null | undefined): string { return this.catalog.label(code); }

  isFrozen(p: ApprovalPolicyDto): boolean { return p.actionType === FROZEN_ACTION; }

  load(): void {
    const action = this.route.snapshot.paramMap.get('actionType');
    if (!action) return;
    this.loading.set(true);
    this.api.get<ApprovalPolicyDto>(`admin/approval-policies/${encodeURIComponent(action)}`).subscribe({
      next: r => { this.policy.set(r.data); this.loading.set(false); },
      error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); }
    });
  }

  startEdit(): void {
    const p = this.policy();
    if (!p) return;
    this.proposer.set(p.proposerPermission);
    this.approver.set(p.approverPermission);
    this.required.set(Math.max(MIN_APPROVERS, p.requiredApprovals));
    this.threshold.set(p.amountThresholdMinor);
    this.expiry.set(p.expiryHours);
    this.stepUp.set(p.stepUpRequired);
    this.sameRole.set(p.forbiddenSameRole);
    this.active.set(p.isActive);
    this.reason.set('');
    this.editing.set(true);
  }

  submitChange(): void {
    const p = this.policy();
    if (!p || this.busy()) return;
    if (!this.requiredValid()) { this.toast.error('Every maker-checker policy needs at least 1 approver (maximum 5).'); return; }
    if (this.reason().trim().length < 5) { this.toast.error('Give a reason of at least 5 characters.'); return; }
    if (!this.codesValid()) { this.toast.error('Pick permissions from the list; nobody can hold a code that is not in the catalog.'); return; }
    if (this.capacityBlocks()) { this.toast.error('Not enough staff could approve under these rules. Adjust them first.'); return; }

    const threshold = this.threshold();
    const body: ProposePolicyChangeRequest = {
      proposerPermission: this.proposer().trim(),
      approverPermission: this.approver().trim(),
      requiredApprovals: Number(this.required()),
      amountThresholdMinor: threshold === null || (threshold as unknown) === '' ? null : Number(threshold),
      expiryHours: Number(this.expiry()),
      stepUpRequired: this.stepUp(),
      forbiddenSameRole: this.sameRole(),
      isActive: this.active(),
      reason: this.reason().trim(),
      rowVersion: p.rowVersion
    };

    this.busy.set(true);
    this.api.post<ApprovalDto>(`admin/approval-policies/${encodeURIComponent(p.actionType)}/change-requests`, body).subscribe({
      next: r => {
        this.busy.set(false);
        this.editing.set(false);
        this.toast.success('Change submitted. It takes effect after another staff member approves it.');
        if (r.data) this.router.navigate(['/approvals', r.data.id]);
      },
      error: e => { this.busy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }
}
