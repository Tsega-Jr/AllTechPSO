import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ApiService } from '../../core/services/api.service';
import { OwnerUnavailable } from '../../shared/components/owner-unavailable/owner-unavailable';
import { FeePlanListItemDto } from '../../shared/models/fees';
import { extractItems } from './fee-plan-detail';
import { fmtDate } from './fee-format';

/** Read-only: assignments live in the Merchant DB and are changed by Merchant.Api, with no Admin approval. */
@Component({
  selector: 'app-merchant-fee-assignments',
  standalone: true,
  imports: [FormsModule, RouterLink, OwnerUnavailable],
  template: `
    <div class="page-head">
      <div>
        <div class="breadcrumb"><span>Financial Configuration</span><span>›</span><span>Merchant Fee Assignments</span></div>
        <h1>Merchant fee assignments</h1>
        <p>Which plan version each merchant uses. Assignments are owned by Merchant.Api (Merchant database); Admin shows them read-only.</p>
      </div>
    </div>

    <div class="toolbar">
      <label class="filter-group"><span>Plan</span>
        <select [ngModel]="planId()" (ngModelChange)="planId.set($event); load()">
          <option value="">All plans</option>
          @for (p of plans(); track p.id) { <option [value]="p.id">{{ p.name }}</option> }
        </select>
      </label>
      <label class="filter-group"><span>Status</span>
        <select [ngModel]="status()" (ngModelChange)="status.set($event); load()">
          <option value="">Any</option>
          <option value="active">active</option>
          <option value="scheduled">scheduled</option>
          <option value="superseded">superseded</option>
          <option value="suspended">suspended</option>
        </select>
      </label>
    </div>

    @if (unavailable()) {
      <app-owner-unavailable feature="Merchant fee assignments" owner="Merchant"
                             needs="GET /internal/v1/merchants/fee-assignments" />
    } @else if (error()) {
      <div class="alert-box">{{ error() }}</div>
    } @else if (items() === null) {
      <div class="loading-row"><span class="spinner"></span> Loading…</div>
    } @else {
      <div class="panel"><div class="table-wrap">
        <table>
          <thead><tr><th>Merchant</th><th>Plan</th><th>Version</th><th>Status</th><th>Effective</th></tr></thead>
          <tbody>
            @for (a of items()!; track $index) {
              <tr>
                <td>{{ field(a, 'merchantName', 'merchantId') }}</td>
                <td>{{ planName(field(a, 'feePlanId')) || field(a, 'feePlanCode', 'planCode') }}</td>
                <td>V{{ field(a, 'versionNumber', 'feePlanVersionNumber') }}</td>
                <td><span class="status-pill" [attr.data-status]="field(a, 'status')">{{ field(a, 'status') }}</span></td>
                <td class="muted">{{ fmtDate(field(a, 'effectiveFromUtc', 'effectiveFrom')) }}</td>
              </tr>
            } @empty { <tr><td colspan="5" class="muted">No assignments match.</td></tr> }
          </tbody>
        </table>
      </div></div>
      <p class="panel-note">Pricing details for each version are on its <a class="link" routerLink="/fees/plans">fee plan</a>.</p>
    }
  `,
  styleUrl: './fees.scss'
})
export class MerchantFeeAssignments implements OnInit {
  private readonly api = inject(ApiService);

  readonly items = signal<unknown[] | null>(null);
  readonly unavailable = signal(false);
  readonly error = signal<string | null>(null);
  readonly plans = signal<FeePlanListItemDto[]>([]);
  readonly planId = signal('');
  readonly status = signal('');

  readonly fmtDate = fmtDate;

  ngOnInit(): void {
    this.api.get<FeePlanListItemDto[]>('admin/fees/plans').subscribe({ next: r => this.plans.set(r.data ?? []) });
    this.load();
  }

  load(): void {
    this.items.set(null);
    this.unavailable.set(false);
    this.error.set(null);
    this.api.get<unknown>('admin/fees/assignments', {
      feePlanId: this.planId() || undefined,
      status: this.status() || undefined,
      pageSize: 100
    }).subscribe({
      next: r => this.items.set(extractItems(r.data)),
      error: e => {
        if (ApiService.isOwnerUnavailable(e)) this.unavailable.set(true);
        else this.error.set(ApiService.errorMessage(e));
      }
    });
  }

  field(item: unknown, ...keys: string[]): string {
    const o = item as Record<string, unknown>;
    for (const k of keys) if (o && o[k] !== undefined && o[k] !== null) return String(o[k]);
    return '—';
  }

  planName(id: string): string {
    return this.plans().find(p => p.id === id)?.name ?? '';
  }
}
