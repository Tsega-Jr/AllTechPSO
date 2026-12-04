import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ApiService } from '../../core/services/api.service';
import { FeeAuditLogDto, Paged } from '../../shared/models/fees';
import { prettyJson } from '../approvals/approval-format';
import { fmtDate, localInputToIso, shortId } from './fee-format';

@Component({
  selector: 'app-fee-audit',
  standalone: true,
  imports: [FormsModule, RouterLink],
  template: `
    <div class="page-head">
      <div>
        <div class="breadcrumb"><span>Financial Configuration</span><span>›</span><span>Fee Change Audit</span></div>
        <h1>Fee change audit</h1>
        <p>Who changed pricing, when and why. Entries come from Admin's central audit log, including approval decisions on fee requests.</p>
      </div>
    </div>

    <div class="toolbar">
      <label class="search-box">
        <input type="search" placeholder="Search action, staff, reason or entity" [ngModel]="search()" (ngModelChange)="search.set($event)" (keydown.enter)="reload()" />
      </label>
      <label class="filter-group"><span>Entity</span>
        <select [ngModel]="entityType()" (ngModelChange)="entityType.set($event); reload()">
          <option value="">All</option>
          @for (t of entityTypes; track t) { <option [value]="t">{{ t }}</option> }
        </select>
      </label>
      <label class="filter-group"><span>From</span>
        <input type="datetime-local" [ngModel]="from()" (ngModelChange)="from.set($event); reload()" /></label>
      <label class="filter-group"><span>To</span>
        <input type="datetime-local" [ngModel]="to()" (ngModelChange)="to.set($event); reload()" /></label>
    </div>

    @if (error()) { <div class="alert-box">{{ error() }}</div> }

    <div class="panel"><div class="table-wrap">
      @if (loading()) {
        <div class="loading-row" style="padding: 20px"><span class="spinner"></span> Loading…</div>
      } @else if (!data()?.items?.length) {
        <div class="empty-inline">No fee changes recorded.</div>
      } @else {
        <table>
          <thead><tr><th>When</th><th>Staff</th><th>Action</th><th>Entity</th><th>Reason</th><th>Approval</th></tr></thead>
          <tbody>
            @for (e of data()!.items; track e.id) {
              <tr class="row-link" (click)="expanded.set(expanded() === e.id ? null : e.id)">
                <td class="muted">{{ fmtDate(e.occurredAtUtc) }}</td>
                <td>{{ e.actorName || (e.actorType === 'system' ? 'System' : shortId(e.actorId)) }}</td>
                <td class="mono">{{ e.action }}</td>
                <td>{{ e.entityType || '—' }} <span class="cell-sub mono">{{ shortId(e.entityId) }}</span></td>
                <td class="muted">{{ e.reasonText || '—' }}</td>
                <td>@if (e.approvalId) { <a class="mono" [routerLink]="['/approvals', e.approvalId]" (click)="$event.stopPropagation()">{{ shortId(e.approvalId) }}</a> } @else { — }</td>
              </tr>
              @if (expanded() === e.id) {
                <tr><td colspan="6">
                  @if (e.before || e.after) {
                    <div class="grid-2-fields">
                      <div><p class="panel-note">Before</p><pre class="json-block">{{ prettyJson(e.before) || '—' }}</pre></div>
                      <div><p class="panel-note">After</p><pre class="json-block">{{ prettyJson(e.after) || '—' }}</pre></div>
                    </div>
                  } @else { <span class="muted">No before/after snapshot for this event.</span> }
                </td></tr>
              }
            }
          </tbody>
        </table>
      }
    </div></div>

    @if ((data()?.totalPages ?? 0) > 1) {
      <div class="pager">
        <span>Page {{ page() }} of {{ totalPages() }}</span>
        <button class="btn btn-ghost btn-xs" type="button" [disabled]="page() <= 1" (click)="page.set(page() - 1); load()">Previous</button>
        <button class="btn btn-ghost btn-xs" type="button" [disabled]="page() >= totalPages()" (click)="page.set(page() + 1); load()">Next</button>
      </div>
    }
  `,
  styleUrl: './fees.scss'
})
export class FeeAudit implements OnInit {
  private readonly api = inject(ApiService);

  readonly data = signal<Paged<FeeAuditLogDto> | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly search = signal('');
  readonly entityType = signal('');
  readonly from = signal('');
  readonly to = signal('');
  readonly page = signal(1);
  readonly expanded = signal<string | null>(null);
  readonly totalPages = computed(() => this.data()?.totalPages ?? 1);
  readonly entityTypes = ['FeePlan', 'FeePlanVersion', 'FeeRule', 'MerchantFeeOverride', 'ProviderFeeSchedule', 'ProviderFeeRule', 'ApprovalRequest'];

  readonly fmtDate = fmtDate;
  readonly shortId = shortId;
  readonly prettyJson = prettyJson;

  ngOnInit(): void { this.load(); }

  reload(): void { this.page.set(1); this.load(); }

  load(): void {
    this.loading.set(true);
    this.api.get<Paged<FeeAuditLogDto>>('admin/fees/audit', {
      search: this.search().trim() || undefined,
      entityType: this.entityType() || undefined,
      from: localInputToIso(this.from()) ?? undefined,
      to: localInputToIso(this.to()) ?? undefined,
      page: this.page(),
      pageSize: 50
    }).subscribe({
      next: r => { this.data.set(r.data); this.loading.set(false); this.error.set(null); },
      error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); }
    });
  }
}
