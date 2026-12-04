import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { ApiService } from '../../core/services/api.service';
import { FeePlanListItemDto, FeeVersionHistoryItemDto, Paged } from '../../shared/models/fees';
import { fmtDate, humanize, localInputToIso, pillStatus, shortId } from './fee-format';

@Component({
  selector: 'app-fee-version-history',
  standalone: true,
  imports: [FormsModule, RouterLink],
  template: `
    <div class="page-head">
      <div>
        <div class="breadcrumb"><span>Financial Configuration</span><span>›</span><span>Fee Version History</span></div>
        <h1>Fee version history</h1>
        <p>Every pricing version across all plans. Historical versions are never edited.</p>
      </div>
    </div>

    <div class="toolbar">
      <label class="filter-group"><span>Plan</span>
        <select [ngModel]="planId()" (ngModelChange)="planId.set($event); reload()">
          <option value="">All plans</option>
          @for (p of plans(); track p.id) { <option [value]="p.id">{{ p.name }}</option> }
        </select>
      </label>
      <label class="filter-group"><span>Status</span>
        <select [ngModel]="status()" (ngModelChange)="status.set($event); reload()">
          <option value="">All statuses</option>
          @for (s of statuses; track s) { <option [value]="s">{{ humanize(s) }}</option> }
        </select>
      </label>
      <label class="filter-group"><span>Created from</span>
        <input type="datetime-local" [ngModel]="from()" (ngModelChange)="from.set($event); reload()" />
      </label>
      <label class="filter-group"><span>Created to</span>
        <input type="datetime-local" [ngModel]="to()" (ngModelChange)="to.set($event); reload()" />
      </label>
    </div>

    @if (error()) { <div class="alert-box">{{ error() }}</div> }

    <div class="panel"><div class="table-wrap">
      @if (loading()) {
        <div class="loading-row" style="padding: 20px"><span class="spinner"></span> Loading…</div>
      } @else if (!data()?.items?.length) {
        <div class="empty-inline">No versions match.</div>
      } @else {
        <table>
          <thead><tr><th>Plan</th><th>Version</th><th>Status</th><th>Effective</th><th>Rules</th><th>Created</th><th>Approved</th><th>Approval</th></tr></thead>
          <tbody>
            @for (v of data()!.items; track v.id) {
              <tr class="row-link" (click)="open(v)">
                <td><span class="cell-title">{{ v.planName }}</span><span class="cell-sub mono">{{ v.planCode }}</span></td>
                <td>V{{ v.versionNumber }}</td>
                <td><span class="status-pill" [attr.data-status]="pillStatus(v.status)">{{ humanize(v.status) }}</span></td>
                <td class="muted">{{ fmtDate(v.effectiveFromUtc) }}{{ v.effectiveToUtc ? ' → ' + fmtDate(v.effectiveToUtc) : '' }}</td>
                <td>{{ v.ruleCount }}</td>
                <td class="muted">{{ fmtDate(v.createdAtUtc) }} · {{ shortId(v.createdBy) }}</td>
                <td class="muted">{{ v.approvedBy ? fmtDate(v.approvedAtUtc) + ' · ' + shortId(v.approvedBy) : '—' }}</td>
                <td>@if (v.approvalRequestId) { <a class="mono" [routerLink]="['/approvals', v.approvalRequestId]" (click)="$event.stopPropagation()">{{ shortId(v.approvalRequestId) }}</a> } @else { — }</td>
              </tr>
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
export class FeeVersionHistory implements OnInit {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);

  readonly data = signal<Paged<FeeVersionHistoryItemDto> | null>(null);
  readonly plans = signal<FeePlanListItemDto[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly planId = signal('');
  readonly status = signal('');
  readonly from = signal('');
  readonly to = signal('');
  readonly page = signal(1);
  readonly totalPages = computed(() => this.data()?.totalPages ?? 1);
  readonly statuses = ['draft', 'pending_approval', 'scheduled', 'active', 'retired', 'rejected'];

  readonly fmtDate = fmtDate;
  readonly humanize = humanize;
  readonly pillStatus = pillStatus;
  readonly shortId = shortId;

  ngOnInit(): void {
    this.api.get<FeePlanListItemDto[]>('admin/fees/plans').subscribe({ next: r => this.plans.set(r.data ?? []) });
    this.load();
  }

  reload(): void { this.page.set(1); this.load(); }

  load(): void {
    this.loading.set(true);
    this.api.get<Paged<FeeVersionHistoryItemDto>>('admin/fees/versions', {
      planId: this.planId() || undefined,
      status: this.status() || undefined,
      from: localInputToIso(this.from()) ?? undefined,
      to: localInputToIso(this.to()) ?? undefined,
      page: this.page(),
      pageSize: 25
    }).subscribe({
      next: r => { this.data.set(r.data); this.loading.set(false); this.error.set(null); },
      error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); }
    });
  }

  open(v: FeeVersionHistoryItemDto): void {
    this.router.navigate(['/fees/plans', v.feePlanId], { queryParams: { tab: 'versions' } });
  }
}
