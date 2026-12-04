import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { ApprovalDto, DecideApprovalRequest } from '../../shared/models/approval';
import {
  APPROVAL_DECIDE, DiffRow, actionLabel, diffJson, executionNote, fmtAmount, fmtDate, humanize,
  modeLabel, pillStatus, prettyJson, shortId
} from './approval-format';

type Decision = 'approve' | 'reject' | 'request-changes';
interface Step { label: string; state: 'done' | 'current' | 'failed' | 'wait'; detail: string; }
interface TimelineEntry { label: string; at: string; note: string | null; tone: 'ok' | 'fail' | ''; }

@Component({
  selector: 'app-approval-detail',
  standalone: true,
  imports: [FormsModule, RouterLink],
  templateUrl: './approval-detail.html',
  styleUrl: './approvals.scss'
})
export class ApprovalDetail implements OnInit {
  private readonly api   = inject(ApiService);
  private readonly auth  = inject(AuthService);
  private readonly toast = inject(ToastService);
  private readonly route = inject(ActivatedRoute);

  readonly approval = signal<ApprovalDto | null>(null);
  readonly loading  = signal(true);
  readonly error    = signal<string | null>(null);
  readonly busy     = signal(false);
  readonly showRaw  = signal(false);
  readonly changedOnly = signal(true);

  readonly decision = signal<Decision | null>(null);
  readonly reason   = signal('');

  readonly canDecideAtAll = APPROVAL_DECIDE.some(p => this.auth.hasPermission(p));

  readonly isMine = computed(() => this.approval()?.requestedBy === this.auth.user()?.id);
  readonly alreadyApproved = computed(() => {
    const a = this.approval();
    const me = this.auth.user()?.id;
    return !!a && a.decisions.some(d => d.decidedBy === me && d.decision === 'approved');
  });
  readonly missingApproverPermission = computed(() => {
    const p = this.approval()?.policy?.approverPermission;
    return !!p && !this.auth.hasPermission(p);
  });

  readonly approveBlockedReason = computed<string | null>(() => {
    if (this.isMine()) return 'You requested this. Someone else must approve it.';
    if (this.alreadyApproved()) return 'You have already approved this request.';
    if (this.missingApproverPermission()) return `The policy requires the '${this.approval()!.policy!.approverPermission}' permission.`;
    return null;
  });

  readonly diff = computed<DiffRow[]>(() => {
    const a = this.approval();
    if (!a) return [];
    const rows = diffJson(a.currentJson, a.proposalJson);
    return this.changedOnly() ? rows.filter(r => r.changed) : rows;
  });

  readonly hasCurrent = computed(() => {
    const c = this.approval()?.currentJson;
    return !!c && c !== '{}';
  });

  readonly steps = computed<Step[]>(() => {
    const a = this.approval();
    if (!a) return [];
    const closed = ['rejected', 'cancelled', 'expired', 'changes_requested'].includes(a.status);
    const approved = a.status === 'approved';
    const exec = a.executionState;
    const local = a.executionMode === 'admin_local';

    const steps: Step[] = [{ label: 'Request created', state: 'done', detail: fmtDate(a.requestedAtUtc) }];

    if (closed) {
      steps.push({ label: humanize(a.status), state: 'failed', detail: 'Stopped before execution.' });
      steps.push({ label: local ? 'Applied in Admin' : 'Dispatched', state: 'wait', detail: 'Not reached' });
      steps.push({ label: 'Executed', state: 'wait', detail: 'Not reached' });
      return steps;
    }

    steps.push(approved && a.requiredApprovals === 0
      ? { label: 'No approval needed', state: 'done', detail: 'Executed without a second approver (policy)' }
      : approved
      ? { label: 'Approval granted', state: 'done', detail: `${a.approvedCount} of ${a.requiredApprovals}` }
      : { label: 'Approval', state: 'current', detail: `${a.approvedCount} of ${a.requiredApprovals} approvals` });

    if (local) {
      steps.push(!approved ? { label: 'Applied in Admin', state: 'wait', detail: 'Not reached' }
        : exec === 'applied' ? { label: 'Applied in Admin', state: 'done', detail: 'Recorded' }
        : exec === 'failed' ? { label: 'Apply failed', state: 'failed', detail: a.lastError ?? 'See error' }
        : { label: 'Applying', state: 'current', detail: 'In progress' });
    } else {
      steps.push(!approved ? { label: 'Dispatched', state: 'wait', detail: 'Not reached' }
        : { label: 'Dispatched', state: 'done', detail: modeLabel(a.executionMode) });
      steps.push(!approved ? { label: 'Owner accepted', state: 'wait', detail: 'Not reached' }
        : exec === 'applied' ? { label: 'Owner accepted', state: 'done', detail: a.ownerVersion ? `Version ${a.ownerVersion}` : 'Confirmed' }
        : exec === 'rejected_by_owner' ? { label: 'Owner refused', state: 'failed', detail: a.lastError ?? 'Business rejection' }
        : exec === 'failed' ? { label: 'Delivery failed', state: 'failed', detail: a.lastError ?? 'See error' }
        : { label: 'Owner accepted', state: 'current', detail: 'Waiting for the owner service' });
    }

    steps.push(exec === 'applied'
      ? { label: 'Executed', state: 'done', detail: 'Completed' }
      : { label: 'Executed', state: 'wait', detail: 'Not reached' });
    return steps;
  });

  readonly timeline = computed<TimelineEntry[]>(() => {
    const a = this.approval();
    if (!a) return [];
    const me = this.auth.user()?.id;
    const who = (id: string) => (id === me ? 'You' : `Staff ${shortId(id)}`);
    const entries: TimelineEntry[] = [
      { label: `${who(a.requestedBy)} requested ${actionLabel(a.actionType).toLowerCase()}`, at: a.requestedAtUtc, note: a.reason, tone: '' }
    ];
    for (const d of a.decisions) {
      entries.push({
        label: `${who(d.decidedBy)} ${humanize(d.decision)}`,
        at: d.decidedAtUtc,
        note: d.reason,
        tone: d.decision === 'approved' ? 'ok' : d.decision === 'cancelled' ? '' : 'fail'
      });
    }
    return entries;
  });

  readonly actionLabel = actionLabel;
  readonly fmtDate = fmtDate;
  readonly fmtAmount = fmtAmount;
  readonly humanize = humanize;
  readonly pillStatus = pillStatus;
  readonly modeLabel = modeLabel;
  readonly prettyJson = prettyJson;
  readonly shortId = shortId;
  readonly executionNote = executionNote;

  ngOnInit(): void { this.load(); }

  load(): void {
    const id = this.route.snapshot.paramMap.get('id');
    if (!id) return;
    this.loading.set(true);
    this.api.get<ApprovalDto>(`admin/approvals/${id}`).subscribe({
      next: r => { this.approval.set(r.data); this.loading.set(false); this.error.set(null); },
      error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); }
    });
  }

  bannerTone(a: ApprovalDto): string {
    if (a.status === 'approved' && a.executionState === 'applied') return 'good';
    if (a.executionState === 'failed' || a.executionState === 'rejected_by_owner') return 'danger';
    if (a.status === 'changes_requested') return 'warn';
    return '';
  }

  start(d: Decision): void { this.decision.set(d); this.reason.set(''); }
  close(): void { this.decision.set(null); }

  decisionTitle(d: Decision): string {
    return d === 'approve' ? 'Approve request' : d === 'reject' ? 'Reject request' : 'Request changes';
  }

  submit(): void {
    const a = this.approval();
    const d = this.decision();
    if (!a || !d || this.busy()) return;
    if (!this.reason().trim()) { this.toast.error('A reason is required.'); return; }

    const body: DecideApprovalRequest = { reason: this.reason().trim(), rowVersion: a.rowVersion };
    this.busy.set(true);
    this.api.post<ApprovalDto>(`admin/approvals/${a.id}/${d}`, body).subscribe({
      next: r => {
        this.busy.set(false);
        this.decision.set(null);
        this.approval.set(r.data);
        this.toast.success(d === 'approve' ? 'Approval recorded.' : d === 'reject' ? 'Request rejected.' : 'Changes requested.');
      },
      error: e => { this.busy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  cancel(): void {
    const a = this.approval();
    if (!a || this.busy()) return;
    this.busy.set(true);
    this.api.post<ApprovalDto>(`admin/approvals/${a.id}/cancel`, {}).subscribe({
      next: r => { this.busy.set(false); this.approval.set(r.data); this.toast.success('Request cancelled.'); },
      error: e => { this.busy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  retry(): void {
    const a = this.approval();
    if (!a || this.busy()) return;
    this.busy.set(true);
    this.api.post<ApprovalDto>(`admin/approvals/${a.id}/retry-execution`, {}).subscribe({
      next: r => { this.busy.set(false); this.approval.set(r.data); this.toast.success('Retry queued. Check Execution History for the result.'); },
      error: e => { this.busy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  canRetry(a: ApprovalDto): boolean {
    return a.status === 'approved' && a.executionState === 'failed' && a.executionMode !== 'owner_sync' && this.canDecideAtAll;
  }
}
