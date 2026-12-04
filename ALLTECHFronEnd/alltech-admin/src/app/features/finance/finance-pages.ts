import { Directive, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { Observable, Subject, catchError, debounceTime, distinctUntilChanged, of, switchMap } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { MerchantNameCache } from '../../core/services/merchant-names.service';
import { ToastService } from '../../core/services/toast.service';
import { AdminMerchantListItemDto } from '../../shared/models/admin';
import { ApiResponse } from '../../shared/models/api-response';
import { ApprovalDto } from '../../shared/models/approval';
import { PagedResult } from '../../shared/models/identity';
import { AdminFinancialSummaryDto } from '../../shared/models/payment';
import {
  approvalLabel, approvalTone, bannerFor, day, humanize, money, shortId, stepperFor, toneFor, when
} from './finance-format';
import { FinanceAction, FinanceKind, FinanceService } from './finance.service';

/** Shared behaviour for the Financial Operations screens: approval-gated actions. */
@Directive()
export abstract class FinanceBase {
  protected readonly finance = inject(FinanceService);
  protected readonly toast = inject(ToastService);
  protected readonly auth = inject(AuthService);
  readonly merchants = inject(MerchantNameCache);

  readonly money = money;
  readonly when = when;
  readonly day = day;
  readonly shortId = shortId;
  readonly humanize = humanize;
  readonly toneFor = toneFor;
  readonly approvalLabel = approvalLabel;
  readonly approvalTone = approvalTone;

  /** Approvals per record id, newest first. */
  readonly approvals = signal<Record<string, ApprovalDto[]>>({});
  readonly pendingAction = signal<FinanceAction | null>(null);
  readonly submitting = signal(false);

  latestApproval(id: string): ApprovalDto | null {
    return this.approvals()[id]?.[0] ?? null;
  }

  /** Actions the current user may request. Every one goes through maker-checker approval. */
  allowed(actions: FinanceAction[]): FinanceAction[] {
    return actions.filter(a => this.auth.hasPermission(a.permission));
  }

  isPending(action: FinanceAction): boolean {
    if (!action.targetId) return false;
    return (this.approvals()[action.targetId] ?? []).some(a => a.status === 'pending' && a.actionType === action.actionType);
  }

  ask(action: FinanceAction, event?: Event): void {
    event?.stopPropagation();
    this.pendingAction.set(action);
  }

  submit(reason: string): void {
    const action = this.pendingAction();
    if (!action) return;
    this.submitting.set(true);
    this.finance.requestApproval(action, reason).subscribe({
      next: r => {
        this.submitting.set(false);
        this.pendingAction.set(null);
        const a = r.data;
        // The server applies the live policy, so trust its answer over how the button was worded.
        if (a?.status === 'approved') {
          this.toast.success('Sent to Payment. It will be applied shortly; follow it in the approval history.', 'Action sent');
        } else {
          this.toast.success(a
            ? `Submitted for approval (${a.requiredApprovals} approval${a.requiredApprovals === 1 ? '' : 's'} needed). Nothing changes in Payment until it is approved.`
            : 'Submitted for approval.', 'Approval requested');
        }
        if (action.targetId) this.refreshApprovals([action.targetId]);
        this.afterSubmit(action, a);
      },
      error: e => {
        this.submitting.set(false);
        this.toast.error(ApiService.errorMessage(e));
      }
    });
  }

  /** Hook for pages that need to react to a new request (e.g. open it). */
  protected afterSubmit(_action: FinanceAction, _approval: ApprovalDto | null): void {}

  protected refreshApprovals(ids: string[]): void {
    if (!ids.length) return;
    this.finance.approvalsFor(ids).pipe(catchError(() => of({} as Record<string, ApprovalDto[]>))).subscribe(map => {
      this.approvals.update(current => {
        const next = { ...current };
        for (const id of ids) next[id] = map[id] ?? [];
        return next;
      });
    });
  }
}

@Directive()
export abstract class FinanceListPage<T extends { id: string; merchantId: string }> extends FinanceBase implements OnInit {
  protected readonly api = inject(ApiService);
  protected readonly router = inject(Router);
  private readonly listRoute = inject(ActivatedRoute, { optional: true });
  private readonly merchantSearch$ = new Subject<string>();

  abstract readonly kind: FinanceKind;
  abstract readonly statuses: string[];
  abstract actionsFor(row: T): FinanceAction[];

  readonly page = signal(1);
  readonly pageSize = signal(25);
  readonly search = signal('');
  readonly status = signal('');
  readonly merchantId = signal('');
  readonly merchantQuery = signal('');
  readonly merchantOptions = signal<AdminMerchantListItemDto[]>([]);
  readonly merchantPickerOpen = signal(false);
  readonly startDate = signal('');
  readonly endDate = signal('');

  readonly result = signal<PagedResult<T> | null>(null);
  readonly summary = signal<AdminFinancialSummaryDto | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly unavailable = signal(false);

  readonly rows = computed(() => this.result()?.items ?? []);
  readonly totalPages = computed(() => Math.max(1, this.result()?.totalPages ?? 1));
  readonly summaryStatuses = computed(() =>
    Object.entries(this.summary()?.byStatus ?? {}).sort((a, b) => b[1] - a[1]).slice(0, 4));

  ngOnInit(): void {
    this.merchantSearch$.pipe(
      debounceTime(250),
      distinctUntilChanged(),
      switchMap(q => this.api.get<PagedResult<AdminMerchantListItemDto>>('admin/merchants', { page: 1, pageSize: 15, search: q || undefined })
        .pipe(catchError(() => of(null))))
    ).subscribe(r => this.merchantOptions.set(r?.data?.items ?? []));
    // Lets links such as the dashboard's finance queue open the list pre-filtered.
    const status = this.listRoute?.snapshot?.queryParamMap?.get('status');
    if (status && this.statuses.includes(status)) this.status.set(status);
    this.load();
    this.loadSummary();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.finance.list<T>(this.kind, this.page(), this.pageSize(), {
      search: this.search(), status: this.status(), merchantId: this.merchantId(),
      startDate: this.startDate(), endDate: this.endDate()
    }).subscribe({
      next: r => {
        this.result.set(r.data);
        this.loading.set(false);
        this.unavailable.set(false);
        const items = r.data?.items ?? [];
        this.merchants.load(items.map(i => i.merchantId)).subscribe();
        this.refreshApprovals(items.map(i => i.id));
      },
      error: e => {
        this.loading.set(false);
        if (ApiService.isOwnerUnavailable(e)) this.unavailable.set(true);
        else this.error.set(ApiService.errorMessage(e));
      }
    });
  }

  loadSummary(): void {
    this.finance.summary(this.kind).subscribe({
      next: r => this.summary.set(r.data),
      error: () => this.summary.set(null)
    });
  }

  applyFilters(): void { this.page.set(1); this.load(); }

  clearFilters(): void {
    this.search.set(''); this.status.set(''); this.startDate.set(''); this.endDate.set('');
    this.clearMerchant(false);
    this.applyFilters();
  }

  goto(page: number): void {
    if (page < 1 || page > this.totalPages()) return;
    this.page.set(page);
    this.load();
  }

  open(row: T): void {
    this.router.navigate([`/${this.kind}`, row.id]);
  }

  copy(value: string, event: Event): void {
    event.stopPropagation();
    navigator.clipboard?.writeText(value).then(() => this.toast.show('Copied to clipboard.', 'info'));
  }

  onMerchantQuery(value: string): void {
    this.merchantQuery.set(value);
    this.merchantPickerOpen.set(true);
    if (this.merchantId()) this.merchantId.set('');
    this.merchantSearch$.next(value.trim());
  }

  pickMerchant(m: AdminMerchantListItemDto): void {
    const name = m.legalName || m.name;
    this.merchants.remember(m.id, name);
    this.merchantId.set(m.id);
    this.merchantQuery.set(name);
    this.merchantPickerOpen.set(false);
    this.applyFilters();
  }

  clearMerchant(reload = true): void {
    this.merchantId.set('');
    this.merchantQuery.set('');
    this.merchantPickerOpen.set(false);
    if (reload) this.applyFilters();
  }

  inputValue(event: Event): string {
    return (event.target as HTMLInputElement | HTMLSelectElement).value;
  }
}

@Directive()
export abstract class FinanceDetailPage<T extends { id: string; merchantId: string; status: string }> extends FinanceBase implements OnInit {
  protected readonly route = inject(ActivatedRoute);

  abstract readonly kind: 'refund' | 'settlement' | 'payout';
  protected abstract fetch(id: string): Observable<ApiResponse<T>>;
  protected abstract loadExtras(record: T): void;
  abstract actionsFor(record: T): FinanceAction[];

  readonly id = signal('');
  readonly record = signal<T | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly unavailable = signal(false);

  readonly approval = computed(() => this.latestApproval(this.id()));
  readonly steps = computed(() => stepperFor(this.approval()));
  readonly banner = computed(() => {
    const r = this.record();
    return r ? bannerFor(this.kind, r.status, this.approval()) : null;
  });
  readonly history = computed(() => this.approvals()[this.id()] ?? []);

  ngOnInit(): void {
    this.id.set(this.route.snapshot.paramMap.get('id') ?? '');
    this.reload();
  }

  reload(): void {
    this.fetch(this.id()).subscribe({
      next: r => {
        const record = r.data;
        this.record.set(record);
        this.loading.set(false);
        if (!record) return;
        this.merchants.load([record.merchantId]).subscribe();
        this.refreshApprovals([record.id]);
        this.loadExtras(record);
      },
      error: e => {
        this.loading.set(false);
        if (ApiService.isOwnerUnavailable(e)) this.unavailable.set(true);
        else this.error.set(ApiService.errorMessage(e));
      }
    });
  }

  copy(value: string | null | undefined): void {
    if (!value) return;
    navigator.clipboard?.writeText(value).then(() => this.toast.show('Copied to clipboard.', 'info'));
  }
}

/**
 * One server-paged list (page, rows, loading and owner-outage state). Used by the
 * Ledger, Reconciliation and Disputes screens, which have several lists per page.
 */
export class PagedQuery<T> {
  readonly page = signal(1);
  readonly result = signal<PagedResult<T> | null>(null);
  readonly loading = signal(false);
  readonly loaded = signal(false);
  readonly error = signal<string | null>(null);
  readonly unavailable = signal(false);

  readonly rows = computed(() => this.result()?.items ?? []);
  readonly totalPages = computed(() => Math.max(1, this.result()?.totalPages ?? 1));
  readonly totalCount = computed(() => this.result()?.totalCount ?? 0);

  constructor(
    private readonly fetch: (page: number, pageSize: number) => Observable<ApiResponse<PagedResult<T>>>,
    private readonly onRows?: (rows: T[]) => void,
    readonly pageSize = 25
  ) {}

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.fetch(this.page(), this.pageSize).subscribe({
      next: r => {
        this.result.set(r.data);
        this.loading.set(false);
        this.loaded.set(true);
        this.unavailable.set(false);
        this.onRows?.(r.data?.items ?? []);
      },
      error: e => {
        this.loading.set(false);
        this.loaded.set(true);
        if (ApiService.isOwnerUnavailable(e)) this.unavailable.set(true);
        else this.error.set(ApiService.errorMessage(e));
      }
    });
  }

  /** Back to page 1 and reload, e.g. after a filter changes. */
  reset(): void {
    this.page.set(1);
    this.load();
  }

  goto(page: number): void {
    if (page < 1 || page > this.totalPages()) return;
    this.page.set(page);
    this.load();
  }
}
