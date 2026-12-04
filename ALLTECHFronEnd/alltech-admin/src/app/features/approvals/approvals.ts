import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { ApprovalDto, ApprovalSummaryDto, PagedApprovals } from '../../shared/models/approval';
import { actionLabel, fmtAmount, fmtDate, humanize, pillStatus, shortId } from './approval-format';

interface Kpi { key: string; label: string; value: number; status: string; execution?: string; }

/**
 * Approval queue. The same component serves "My requests" (route data `mine: true`).
 */
@Component({
  selector: 'app-approvals',
  standalone: true,
  imports: [FormsModule, RouterLink],
  templateUrl: './approvals.html',
  styleUrl: './approvals.scss'
})
export class Approvals implements OnInit {
  private readonly api    = inject(ApiService);
  private readonly auth   = inject(AuthService);
  private readonly route  = inject(ActivatedRoute);
  private readonly router = inject(Router);

  readonly mine = !!this.route.snapshot.data['mine'];

  readonly page           = signal(1);
  readonly pageSize       = 20;
  readonly statusFilter   = signal(this.mine ? '' : 'pending');
  readonly executionFilter = signal('');
  readonly moduleFilter   = signal('');
  readonly priorityFilter = signal('');
  readonly categoryFilter = signal('');
  readonly search         = signal('');

  readonly items   = signal<PagedApprovals | null>(null);
  readonly summary = signal<ApprovalSummaryDto | null>(null);
  readonly loading = signal(false);
  readonly error   = signal<string | null>(null);

  readonly statuses   = ['pending', 'approved', 'rejected', 'changes_requested', 'cancelled', 'expired'];
  readonly modules    = ['admin', 'merchant', 'payment'];
  readonly priorities = ['low', 'medium', 'high', 'critical'];
  readonly categories = [
    { value: 'fee.', label: 'Fees & pricing' },
    { value: 'provider_fee.', label: 'Provider costs' },
    { value: 'merchant.', label: 'Merchants' },
    { value: 'approval.policy', label: 'Approval policies' },
    { value: 'provider.', label: 'Providers' },
    { value: 'routing.', label: 'Routing' },
    { value: 'refund.', label: 'Refunds' },
    { value: 'settlement.', label: 'Settlements' },
    { value: 'ledger.', label: 'Ledger' }
  ];

  readonly kpis = computed<Kpi[]>(() => {
    const s = this.summary();
    if (!s) return [];
    return [
      { key: 'pending',  label: 'Pending',          value: s.pending,          status: 'pending' },
      { key: 'approved', label: 'Approved',         value: s.approved,         status: 'approved' },
      { key: 'rejected', label: 'Rejected',         value: s.rejected,         status: 'rejected' },
      { key: 'changes',  label: 'Changes requested', value: s.changesRequested, status: 'changes_requested' },
      { key: 'failed',   label: 'Execution failed', value: s.executionFailed,  status: 'approved', execution: 'failed' },
      { key: 'done',     label: 'Completed',        value: s.completed,        status: 'approved', execution: 'applied' }
    ];
  });

  readonly totalPages = computed(() => this.items()?.totalPages ?? 1);

  readonly actionLabel = actionLabel;
  readonly fmtDate = fmtDate;
  readonly fmtAmount = fmtAmount;
  readonly humanize = humanize;
  readonly pillStatus = pillStatus;
  readonly shortId = shortId;

  ngOnInit(): void {
    // Deep links such as /approvals?category=fee. (used by Fee Approval Queue).
    const q = this.route.snapshot.queryParamMap;
    if (q.get('category')) this.categoryFilter.set(q.get('category')!);
    if (q.has('status')) this.statusFilter.set(q.get('status') ?? '');
    if (!this.mine) this.loadSummary();
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.get<PagedApprovals>('admin/approvals', {
      status:           this.statusFilter() || undefined,
      executionState:   this.executionFilter() || undefined,
      module:           this.moduleFilter() || undefined,
      priority:         this.priorityFilter() || undefined,
      actionTypePrefix: this.categoryFilter() || undefined,
      search:           this.search().trim() || undefined,
      mine:             this.mine || undefined,
      page:             this.page(),
      pageSize:         this.pageSize
    }).subscribe({
      next: r => { this.items.set(r.data); this.loading.set(false); },
      error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); }
    });
  }

  loadSummary(): void {
    this.api.get<ApprovalSummaryDto>('admin/approvals/summary').subscribe({
      next: r => this.summary.set(r.data),
      error: () => this.summary.set(null)
    });
  }

  refresh(): void {
    if (!this.mine) this.loadSummary();
    this.load();
  }

  onFilterChange(): void { this.page.set(1); this.load(); }

  applyKpi(k: Kpi): void {
    this.statusFilter.set(k.status);
    this.executionFilter.set(k.execution ?? '');
    this.onFilterChange();
  }

  isKpiSelected(k: Kpi): boolean {
    return this.statusFilter() === k.status && this.executionFilter() === (k.execution ?? '');
  }

  clearFilters(): void {
    this.statusFilter.set('');
    this.executionFilter.set('');
    this.moduleFilter.set('');
    this.priorityFilter.set('');
    this.categoryFilter.set('');
    this.search.set('');
    this.onFilterChange();
  }

  goToPage(p: number): void {
    this.page.set(Math.min(Math.max(1, p), this.totalPages()));
    this.load();
  }

  open(a: ApprovalDto): void { this.router.navigate(['/approvals', a.id]); }

  isMine(a: ApprovalDto): boolean { return a.requestedBy === this.auth.user()?.id; }
}
