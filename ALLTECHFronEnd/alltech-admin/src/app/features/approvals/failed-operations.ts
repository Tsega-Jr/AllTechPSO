import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import Swal from 'sweetalert2';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { ApprovalDto, FailedOperationDto, FailedOperationPayloadDto } from '../../shared/models/approval';
import { APPROVAL_DECIDE, actionLabel, fmtDate, humanize, pillStatus, prettyJson, shortId } from './approval-format';

@Component({
  selector: 'app-failed-operations',
  standalone: true,
  imports: [FormsModule, RouterLink],
  template: `
    <div class="page-head">
      <div>
        <div class="breadcrumb"><span>Approvals &amp; Workflows</span><span>›</span><span>Failed Operations</span></div>
        <h1>Failed operations</h1>
        <p>Approved work the owner service did not accept, or that failed inside Admin. A failed row is never shown as executed.
           Business rejections from an owner are not retried; inspect them first.</p>
      </div>
      <button class="btn btn-ghost btn-sm" type="button" (click)="load()">↻ Refresh</button>
    </div>

    <div class="toolbar">
      <label class="filter-group">
        <span>Status</span>
        <select [ngModel]="status()" (ngModelChange)="status.set($event)">
          <option value="">All</option>
          <option value="failed">Failed</option>
          <option value="retrying">Retrying</option>
          <option value="rejected_by_owner">Rejected by owner</option>
        </select>
      </label>
    </div>

    @if (error()) { <div class="alert-box">{{ error() }}</div> }

    <div class="panel">
      <div class="table-wrap">
        @if (loading()) {
          <div class="loading-row" style="padding: 20px"><span class="spinner"></span> Loading…</div>
        } @else if (!filtered().length) {
          <div class="empty-inline">No failed operations. Everything approved has been delivered or is still in progress.</div>
        } @else {
          <table>
            <thead>
              <tr>
                <th>Operation</th><th>Approval</th><th>Action</th><th>Endpoint</th><th>Failure</th>
                <th>Attempts</th><th>Last attempt</th><th>Next retry</th><th>Status</th><th></th>
              </tr>
            </thead>
            <tbody>
              @for (op of filtered(); track op.id) {
                <tr>
                  <td class="mono">{{ shortId(op.id) }}<span class="cell-sub">{{ op.source }}</span></td>
                  <td class="mono"><a [routerLink]="['/approvals', op.approvalId]">{{ shortId(op.approvalId) }}</a></td>
                  <td><span class="cell-title">{{ actionLabel(op.actionType) }}</span><span class="cell-sub">{{ op.module }}</span></td>
                  <td class="mono">{{ op.endpoint || 'Admin' }}</td>
                  <td><span class="error-text">{{ op.reason }}</span></td>
                  <td>{{ op.attempts }}</td>
                  <td class="muted">{{ fmtDate(op.lastAttemptAtUtc) }}</td>
                  <td class="muted">{{ fmtDate(op.nextAttemptAtUtc) }}</td>
                  <td><span class="status-pill" [attr.data-status]="pillStatus(op.status)">{{ humanize(op.status) }}</span></td>
                  <td>
                    <div class="row-actions">
                      <button class="btn btn-ghost btn-xs" type="button" (click)="showPayload(op)">Payload</button>
                      @if (op.canRetry && canRetry) {
                        <button class="btn btn-primary btn-xs" type="button" [disabled]="busy() === op.id" (click)="retry(op)">Retry</button>
                      }
                    </div>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        }
      </div>
    </div>

    @if (payload(); as p) {
      <div class="scrim" (click)="payload.set(null)"></div>
      <div class="modal modal-lg" role="dialog" aria-modal="true">
        <div class="modal-head">
          <h3>Payload · {{ shortId(p.approvalId) }}</h3>
          <button class="icon-btn" type="button" (click)="payload.set(null)" aria-label="Close">✕</button>
        </div>
        <dl class="facts">
          <div><dt>Endpoint</dt><dd class="small mono">{{ p.endpoint || 'Applied in Admin' }}</dd></div>
          <div><dt>Idempotency key</dt><dd class="small mono">{{ p.idempotencyKey || '—' }}</dd></div>
        </dl>
        <pre class="json-block">{{ prettyJson(p.payloadJson) }}</pre>
        <div class="modal-foot">
          <button class="btn btn-ghost btn-sm" type="button" (click)="payload.set(null)">Close</button>
        </div>
      </div>
    }
  `,
  styleUrl: './approvals.scss'
})
export class FailedOperations implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);

  readonly items = signal<FailedOperationDto[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly status = signal('');
  readonly busy = signal<string | null>(null);
  readonly payload = signal<FailedOperationPayloadDto | null>(null);

  readonly canRetry = APPROVAL_DECIDE.some(p => this.auth.hasPermission(p));

  readonly filtered = computed(() => {
    const s = this.status();
    return this.items().filter(i => !s || i.status === s);
  });

  readonly actionLabel = actionLabel;
  readonly fmtDate = fmtDate;
  readonly humanize = humanize;
  readonly pillStatus = pillStatus;
  readonly prettyJson = prettyJson;
  readonly shortId = shortId;

  ngOnInit(): void { this.load(); }

  load(): void {
    this.loading.set(true);
    this.api.get<FailedOperationDto[]>('admin/approvals/failed-operations').subscribe({
      next: r => { this.items.set(r.data ?? []); this.loading.set(false); this.error.set(null); },
      error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); }
    });
  }

  showPayload(op: FailedOperationDto): void {
    this.api.get<FailedOperationPayloadDto>(`admin/approvals/failed-operations/${op.id}/payload`).subscribe({
      next: r => this.payload.set(r.data),
      error: e => this.toast.error(ApiService.errorMessage(e))
    });
  }

  async retry(op: FailedOperationDto): Promise<void> {
    const confirm = await Swal.fire({
      title: 'Retry this operation?',
      text: `${actionLabel(op.actionType)} will be sent again with the same idempotency key.`,
      icon: 'question',
      showCancelButton: true,
      confirmButtonText: 'Retry'
    });
    if (!confirm.isConfirmed) return;

    this.busy.set(op.id);
    this.api.post<ApprovalDto>(`admin/approvals/failed-operations/${op.id}/retry`, {}).subscribe({
      next: () => { this.busy.set(null); this.toast.success('Retry queued. A retry is not a success until the owner confirms.'); this.load(); },
      error: e => { this.busy.set(null); this.toast.error(ApiService.errorMessage(e)); }
    });
  }
}
