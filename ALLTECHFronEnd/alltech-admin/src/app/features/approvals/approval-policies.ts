import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { ApiService } from '../../core/services/api.service';
import { PermissionCatalog } from '../../core/services/permission-catalog.service';
import { ApprovalPolicyDto } from '../../shared/models/approval';
import { actionLabel, fmtAmount, fmtDate } from './approval-format';

@Component({
  selector: 'app-approval-policies',
  standalone: true,
  imports: [FormsModule, RouterLink],
  template: `
    <div class="page-head">
      <div>
        <div class="breadcrumb"><span>Approvals &amp; Workflows</span><span>›</span><span>Approval Policies</span></div>
        <h1>Approval policies</h1>
        <p>Who may propose and approve each sensitive action. A policy decides who may approve, not whether execution succeeded.
           Amount thresholds are in minor units (1 ETB = 100).</p>
      </div>
    </div>

    <div class="toolbar">
      <label class="search-box">
        <input type="search" placeholder="Search policies" [ngModel]="search()" (ngModelChange)="search.set($event)" />
      </label>
      <label class="filter-group">
        <span>Module</span>
        <select [ngModel]="module()" (ngModelChange)="module.set($event)">
          <option value="">All modules</option>
          @for (m of modules(); track m) { <option [value]="m">{{ m }}</option> }
        </select>
      </label>
    </div>

    @if (error()) { <div class="alert-box">{{ error() }}</div> }

    <div class="panel">
      <div class="table-wrap">
        @if (loading()) {
          <div class="loading-row" style="padding: 20px"><span class="spinner"></span> Loading policies…</div>
        } @else if (!filtered().length) {
          <div class="empty-inline">No policies match.</div>
        } @else {
          <table>
            <thead>
              <tr>
                <th>Policy</th><th>Module</th><th>Proposer</th><th>Approver</th><th>Approvals</th>
                <th>Threshold</th><th>Expiry</th><th>Same role</th><th>Status</th><th>Updated</th>
              </tr>
            </thead>
            <tbody>
              @for (p of filtered(); track p.actionType) {
                <tr class="row-link" (click)="open(p)">
                  <td>
                    <a class="cell-title" [routerLink]="['/approvals/policies', p.actionType]" (click)="$event.stopPropagation()">{{ p.displayName || actionLabel(p.actionType) }}</a>
                    <span class="cell-sub mono">{{ p.actionType }}</span>
                  </td>
                  <td>{{ p.targetModule || '—' }}</td>
                  <td>{{ catalog.label(p.proposerPermission) }}<span class="cell-sub mono">{{ p.proposerPermission }}</span></td>
                  <td>{{ catalog.label(p.approverPermission) }}<span class="cell-sub mono">{{ p.approverPermission }}</span></td>
                  <td>{{ p.requiredApprovals }}</td>
                  <td>{{ p.amountThresholdMinor !== null ? fmtAmount(p.amountThresholdMinor, 'ETB') : '—' }}</td>
                  <td>{{ p.expiryHours }} h</td>
                  <td>{{ p.forbiddenSameRole ? 'Blocked' : 'Allowed' }}</td>
                  <td>
                    <span class="status-pill" [attr.data-status]="p.isActive ? 'active' : 'Cancelled'">{{ p.isActive ? 'active' : 'inactive' }}</span>
                    @if (p.pendingChangeApprovalId) { <span class="cell-sub">change pending</span> }
                  </td>
                  <td class="muted">{{ p.updatedAtUtc ? fmtDate(p.updatedAtUtc) : 'Seeded default' }}</td>
                </tr>
              }
            </tbody>
          </table>
        }
      </div>
    </div>
  `,
  styleUrl: './approvals.scss'
})
export class ApprovalPolicies implements OnInit {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  readonly catalog = inject(PermissionCatalog);

  readonly policies = signal<ApprovalPolicyDto[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly search = signal('');
  readonly module = signal('');

  readonly modules = computed(() => Array.from(new Set(this.policies().map(p => p.targetModule).filter((m): m is string => !!m))).sort());

  readonly filtered = computed(() => {
    const s = this.search().trim().toLowerCase();
    const m = this.module();
    return this.policies().filter(p =>
      (!m || p.targetModule === m) &&
      (!s || p.actionType.includes(s) || (p.displayName ?? '').toLowerCase().includes(s) ||
        p.approverPermission.includes(s) || p.proposerPermission.includes(s) ||
        this.catalog.label(p.approverPermission).toLowerCase().includes(s) ||
        this.catalog.label(p.proposerPermission).toLowerCase().includes(s)));
  });

  readonly actionLabel = actionLabel;
  readonly fmtAmount = fmtAmount;
  readonly fmtDate = fmtDate;

  ngOnInit(): void {
    this.catalog.load(); // descriptions only; codes still show if it can't load
    this.api.get<ApprovalPolicyDto[]>('admin/approval-policies').subscribe({
      next: r => { this.policies.set(r.data ?? []); this.loading.set(false); },
      error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); }
    });
  }

  open(p: ApprovalPolicyDto): void { this.router.navigate(['/approvals/policies', p.actionType]); }
}
