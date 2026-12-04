import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { ApiService } from '../../core/services/api.service';
import { ExecutionDto, PagedExecutions } from '../../shared/models/approval';
import { actionLabel, fmtDate, humanize, modeLabel, pillStatus, shortId } from './approval-format';

@Component({
  selector: 'app-execution-history',
  standalone: true,
  imports: [FormsModule, RouterLink],
  template: `
    <div class="page-head">
      <div>
        <div class="breadcrumb"><span>Approvals &amp; Workflows</span><span>›</span><span>Execution History</span></div>
        <h1>Execution history</h1>
        <p>What happened after each approval: dispatched to an owner service, called directly, or applied inside Admin.
           Applying is not success; only "applied" means the change took effect.</p>
      </div>
      <button class="btn btn-ghost btn-sm" type="button" (click)="load()">↻ Refresh</button>
    </div>

    <div class="toolbar">
      <label class="filter-group">
        <span>Execution</span>
        <select [ngModel]="state()" (ngModelChange)="state.set($event); page.set(1); load()">
          <option value="">All states</option>
          @for (s of states; track s) { <option [value]="s">{{ humanize(s) }}</option> }
        </select>
      </label>
      <label class="filter-group">
        <span>Module</span>
        <select [ngModel]="module()" (ngModelChange)="module.set($event); page.set(1); load()">
          <option value="">All modules</option>
          @for (m of modules; track m) { <option [value]="m">{{ m }}</option> }
        </select>
      </label>
    </div>

    @if (error()) { <div class="alert-box">{{ error() }}</div> }

    <div class="panel">
      <div class="table-wrap">
        @if (loading()) {
          <div class="loading-row" style="padding: 20px"><span class="spinner"></span> Loading executions…</div>
        } @else if (!data()?.items?.length) {
          <div class="empty-inline">No approved requests have been executed yet.</div>
        } @else {
          <table>
            <thead>
              <tr>
                <th>Approval</th><th>Action</th><th>Route</th><th>Endpoint</th><th>Execution</th>
                <th>Outbox</th><th>Attempts</th><th>Last attempt</th><th>Next retry</th><th>Response</th>
              </tr>
            </thead>
            <tbody>
              @for (e of data()!.items; track e.approvalId) {
                <tr class="row-link" (click)="open(e)">
                  <td class="mono"><a [routerLink]="['/approvals', e.approvalId]" (click)="$event.stopPropagation()">{{ shortId(e.approvalId) }}</a></td>
                  <td><span class="cell-title">{{ actionLabel(e.actionType) }}</span><span class="cell-sub">{{ e.module }}</span></td>
                  <td>{{ modeLabel(e.executionMode) }}</td>
                  <td class="mono">{{ e.endpoint || 'Admin' }}</td>
                  <td><span class="status-pill" [attr.data-status]="pillStatus(e.executionState)">{{ humanize(e.executionState) }}</span></td>
                  <td>{{ e.outboxStatus ? humanize(e.outboxStatus) : '—' }}</td>
                  <td>{{ e.attempts }}</td>
                  <td class="muted">{{ fmtDate(e.lastAttemptAtUtc) }}</td>
                  <td class="muted">{{ fmtDate(e.nextAttemptAtUtc) }}</td>
                  <td>
                    @if (e.lastError) { <span class="error-text">{{ e.lastError }}</span> }
                    @else if (e.ownerVersion) { <span class="muted">Owner version {{ e.ownerVersion }}</span> }
                    @else { <span class="muted">—</span> }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        }
      </div>
    </div>

    @if ((data()?.totalPages ?? 0) > 1) {
      <div class="pager">
        <span>Page {{ page() }} of {{ totalPages() }}</span>
        <button class="btn btn-ghost btn-xs" type="button" [disabled]="page() <= 1" (click)="page.set(page() - 1); load()">Previous</button>
        <button class="btn btn-ghost btn-xs" type="button" [disabled]="page() >= totalPages()" (click)="page.set(page() + 1); load()">Next</button>
      </div>
    }
  `,
  styleUrl: './approvals.scss'
})
export class ExecutionHistory implements OnInit {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);

  readonly data = signal<PagedExecutions | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly state = signal('');
  readonly module = signal('');
  readonly page = signal(1);
  readonly totalPages = computed(() => this.data()?.totalPages ?? 1);

  readonly states = ['applying', 'applied', 'failed', 'rejected_by_owner'];
  readonly modules = ['admin', 'merchant', 'payment'];

  readonly actionLabel = actionLabel;
  readonly fmtDate = fmtDate;
  readonly humanize = humanize;
  readonly modeLabel = modeLabel;
  readonly pillStatus = pillStatus;
  readonly shortId = shortId;

  ngOnInit(): void { this.load(); }

  load(): void {
    this.loading.set(true);
    this.api.get<PagedExecutions>('admin/approvals/executions', {
      executionState: this.state() || undefined,
      module: this.module() || undefined,
      page: this.page(),
      pageSize: 20
    }).subscribe({
      next: r => { this.data.set(r.data); this.loading.set(false); this.error.set(null); },
      error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); }
    });
  }

  open(e: ExecutionDto): void { this.router.navigate(['/approvals', e.approvalId]); }
}
