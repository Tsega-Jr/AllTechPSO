import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { CreateFeePlanRequest, FeePlanDto, FeePlanListItemDto } from '../../shared/models/fees';
import { FEE_EDIT, fmtDate, humanize, pillStatus } from './fee-format';

@Component({
  selector: 'app-fee-plans',
  standalone: true,
  imports: [FormsModule, RouterLink],
  template: `
    <div class="page-head">
      <div>
        <div class="breadcrumb"><span>Financial Configuration</span><span>›</span><span>Fee Plans</span></div>
        <h1>Fee plans</h1>
        <p>Pricing packages merchants are assigned to. Active versions are never edited; create a new version to change pricing.</p>
      </div>
      @if (canEdit) {
        <button class="btn btn-primary btn-sm" type="button" (click)="openCreate()">+ Create fee plan</button>
      }
    </div>

    <div class="toolbar">
      <label class="search-box">
        <input type="search" placeholder="Search code or name" [ngModel]="search()" (ngModelChange)="search.set($event)" (keydown.enter)="load()" />
      </label>
      <label class="filter-group">
        <span>Status</span>
        <select [ngModel]="status()" (ngModelChange)="status.set($event); load()">
          <option value="">All statuses</option>
          @for (s of statuses; track s) { <option [value]="s">{{ s }}</option> }
        </select>
      </label>
    </div>

    @if (error()) { <div class="alert-box">{{ error() }}</div> }

    <div class="panel">
      <div class="table-wrap">
        @if (loading()) {
          <div class="loading-row" style="padding: 20px"><span class="spinner"></span> Loading fee plans…</div>
        } @else if (!plans().length) {
          <div class="empty-inline">No fee plans yet.</div>
        } @else {
          <table>
            <thead>
              <tr><th>Plan code</th><th>Name</th><th>Latest version</th><th>Active versions</th><th>Currencies</th><th>Status</th><th>Updated</th></tr>
            </thead>
            <tbody>
              @for (p of plans(); track p.id) {
                <tr class="row-link" (click)="open(p.id)">
                  <td class="mono"><a [routerLink]="['/fees/plans', p.id]" (click)="$event.stopPropagation()">{{ p.planCode }}</a></td>
                  <td><span class="cell-title">{{ p.name }}</span>@if (p.description) { <span class="cell-sub">{{ p.description }}</span> }</td>
                  <td>
                    @if (p.latestVersionNumber) {
                      V{{ p.latestVersionNumber }}
                      <span class="status-pill" [attr.data-status]="pillStatus(p.latestVersionStatus)">{{ humanize(p.latestVersionStatus) }}</span>
                    } @else { — }
                  </td>
                  <td>{{ activeLabel(p) }}</td>
                  <td><div class="chips">@for (c of p.supportedCurrencies; track c) { <span class="chips-item">{{ c }}</span> }</div></td>
                  <td><span class="status-pill" [attr.data-status]="p.status">{{ p.status }}</span></td>
                  <td class="muted">{{ fmtDate(p.updatedAtUtc ?? p.createdAtUtc) }}</td>
                </tr>
              }
            </tbody>
          </table>
        }
      </div>
    </div>

    @if (creating()) {
      <div class="scrim" (click)="creating.set(false)"></div>
      <aside class="drawer" role="dialog" aria-modal="true">
        <div class="drawer-head">
          <div><h3>Create fee plan</h3><p>Creates the plan and an empty V1 draft. Pricing rules go into the version.</p></div>
          <button class="icon-btn" type="button" (click)="creating.set(false)" aria-label="Close">✕</button>
        </div>
        <div class="field">
          <label for="p-code">Plan code</label>
          <input id="p-code" placeholder="STANDARD_ETB" [ngModel]="code()" (ngModelChange)="code.set($event)" />
          <span class="panel-note">Letters, digits and underscores. Cannot be changed later.</span>
        </div>
        <div class="field">
          <label for="p-name">Plan name</label>
          <input id="p-name" placeholder="Standard Merchant Plan" [ngModel]="name()" (ngModelChange)="name.set($event)" />
        </div>
        <div class="field">
          <label for="p-desc">Description</label>
          <textarea id="p-desc" rows="2" [ngModel]="description()" (ngModelChange)="description.set($event)"></textarea>
        </div>
        <div class="field">
          <label for="p-cur">Supported currencies (comma separated)</label>
          <input id="p-cur" [ngModel]="currencies()" (ngModelChange)="currencies.set($event)" />
        </div>
        <div class="field">
          <label for="p-cat">Applicable merchant categories (comma separated, optional)</label>
          <input id="p-cat" placeholder="retail, ecommerce" [ngModel]="categories()" (ngModelChange)="categories.set($event)" />
        </div>
        <div class="field">
          <label for="p-notes">Internal notes</label>
          <textarea id="p-notes" rows="2" [ngModel]="notes()" (ngModelChange)="notes.set($event)"></textarea>
        </div>
        <div class="drawer-foot actions-bar" style="justify-content: flex-end">
          <button class="btn btn-ghost btn-sm" type="button" (click)="creating.set(false)" [disabled]="busy()">Cancel</button>
          <button class="btn btn-primary btn-sm" type="button" (click)="create()" [disabled]="busy() || !canCreate()">
            {{ busy() ? 'Creating…' : 'Create plan' }}
          </button>
        </div>
      </aside>
    }
  `,
  styleUrl: './fees.scss'
})
export class FeePlans implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);

  readonly canEdit = FEE_EDIT.some(p => this.auth.hasPermission(p));

  readonly plans = signal<FeePlanListItemDto[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly search = signal('');
  readonly status = signal('');
  readonly statuses = ['draft', 'active', 'suspended', 'archived'];

  readonly creating = signal(false);
  readonly busy = signal(false);
  readonly code = signal('');
  readonly name = signal('');
  readonly description = signal('');
  readonly currencies = signal('ETB');
  readonly categories = signal('');
  readonly notes = signal('');
  readonly canCreate = computed(() => /^[A-Za-z0-9_]{3,64}$/.test(this.code().trim()) && this.name().trim().length > 0);

  readonly fmtDate = fmtDate;
  readonly humanize = humanize;
  readonly pillStatus = pillStatus;

  ngOnInit(): void { this.load(); }

  load(): void {
    this.loading.set(true);
    this.api.get<FeePlanListItemDto[]>('admin/fees/plans', {
      status: this.status() || undefined,
      search: this.search().trim() || undefined
    }).subscribe({
      next: r => { this.plans.set(r.data ?? []); this.loading.set(false); this.error.set(null); },
      error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); }
    });
  }

  activeLabel(p: FeePlanListItemDto): string {
    return p.activeVersionNumbers.length ? p.activeVersionNumbers.map(n => `V${n}`).join(', ') : '—';
  }

  open(id: string): void { this.router.navigate(['/fees/plans', id]); }

  openCreate(): void {
    this.code.set(''); this.name.set(''); this.description.set(''); this.currencies.set('ETB');
    this.categories.set(''); this.notes.set('');
    this.creating.set(true);
  }

  create(): void {
    if (!this.canCreate() || this.busy()) return;
    const list = (v: string) => v.split(',').map(s => s.trim()).filter(Boolean);
    const body: CreateFeePlanRequest = {
      planCode: this.code().trim(),
      name: this.name().trim(),
      description: this.description().trim() || null,
      supportedCurrencies: list(this.currencies()),
      merchantCategories: list(this.categories()),
      internalNotes: this.notes().trim() || null
    };
    this.busy.set(true);
    this.api.post<FeePlanDto>('admin/fees/plans', body).subscribe({
      next: r => {
        this.busy.set(false);
        this.creating.set(false);
        this.toast.success('Fee plan created with an empty V1 draft.');
        if (r.data) this.router.navigate(['/fees/plans', r.data.id], { queryParams: { tab: 'rules' } });
      },
      error: e => { this.busy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }
}
