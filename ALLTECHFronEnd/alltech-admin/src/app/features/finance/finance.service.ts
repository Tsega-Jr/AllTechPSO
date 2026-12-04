import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
import { ApiResponse } from '../../shared/models/api-response';
import { ApprovalDto, PagedApprovals } from '../../shared/models/approval';
import { PagedResult } from '../../shared/models/identity';
import {
  AdminFinancialExceptionDto, AdminFinancialSummaryDto, AdminPayoutDto, AdminReconciliationExceptionDto, AdminRefundDto,
  AdminSettlementDto
} from '../../shared/models/payment';
import { money } from './finance-format';

export type FinanceKind = 'refunds' | 'settlements' | 'payouts';

export interface FinanceFilter {
  search?: string;
  status?: string;
  merchantId?: string;
  startDate?: string;
  endDate?: string;
}

/** A change a staff member may ask for. It always becomes an Admin approval, never a direct Payment call. */
export interface FinanceAction {
  actionType: string;
  label: string;
  title: string;
  body: string;
  permission: string;
  targetEntityType: 'Refund' | 'Settlement' | 'Payout' | 'LedgerAccount' | 'ReconciliationRun' | 'ReconciliationException';
  /** Null for actions that do not act on one record (a reconciliation run, a ledger adjustment). */
  targetId: string | null;
  /** Extra fields sent to Payment once approved (the reason is always added). */
  proposal?: Record<string, unknown>;
  /** Payment field that should also carry the reason, when it is not called "reason" (e.g. "notes"). */
  reasonField?: string;
  amountMinor?: number;
  currency?: string;
  current: Record<string, unknown>;
  tone?: 'primary' | 'danger';
  /** Confirm button text; defaults to "Submit for approval". */
  confirmLabel?: string;
}

/**
 * Reads from Payment's staff API (GET only) and raises approval requests in Admin.
 * Approved requests reach Payment through the Admin outbox (/internal/v1).
 */
@Injectable({ providedIn: 'root' })
export class FinanceService {
  private readonly api = inject(ApiService);

  list<T>(kind: FinanceKind, page: number, pageSize: number, filter: FinanceFilter): Observable<ApiResponse<PagedResult<T>>> {
    return this.api.get<PagedResult<T>>(`admin/${kind}`, {
      pageNumber: page,
      pageSize,
      search: filter.search?.trim() || undefined,
      status: filter.status || undefined,
      merchantId: filter.merchantId || undefined,
      startDate: filter.startDate ? new Date(`${filter.startDate}T00:00:00`).toISOString() : undefined,
      endDate: filter.endDate ? new Date(`${filter.endDate}T23:59:59.999`).toISOString() : undefined,
      sortBy: 'createdAtUtc',
      sortDirection: 'desc'
    });
  }

  summary(kind: FinanceKind): Observable<ApiResponse<AdminFinancialSummaryDto>> {
    return this.api.get<AdminFinancialSummaryDto>(`admin/${kind}/summary`);
  }

  refund(id: string) { return this.api.get<AdminRefundDto>(`admin/refunds/${id}`); }
  settlement(id: string) { return this.api.get<AdminSettlementDto>(`admin/settlements/${id}`); }
  payout(id: string) { return this.api.get<AdminPayoutDto>(`admin/payouts/${id}`); }

  /** Any other GET under Payment's staff API, e.g. admin/ledger/accounts. */
  get<T>(path: string, params?: Record<string, string | number | boolean | undefined | null>): Observable<ApiResponse<T>> {
    const clean: Record<string, string | number | boolean> = {};
    for (const [k, v] of Object.entries(params ?? {}))
      if (v !== undefined && v !== null && v !== '') clean[k] = v;
    return this.api.get<T>(path, clean);
  }

  /** Sub-resources such as settlements/{id}/items or payouts/{id}/attempts. */
  part<T>(kind: FinanceKind, id: string, part: 'items' | 'timeline' | 'attempts'): Observable<ApiResponse<T>> {
    return this.api.get<T>(`admin/${kind}/${id}/${part}`);
  }

  /** Approvals raised for these records, newest first per record. */
  approvalsFor(ids: string[]): Observable<Record<string, ApprovalDto[]>> {
    return this.api.get<PagedApprovals>('admin/approvals', {
      targetEntityIds: [...new Set(ids)].slice(0, 100).join(','),
      pageSize: 100
    }).pipe(map(response => {
      const byTarget: Record<string, ApprovalDto[]> = {};
      for (const a of response.data?.items ?? []) {
        if (!a.targetEntityId) continue;
        (byTarget[a.targetEntityId] ??= []).push(a);
      }
      for (const list of Object.values(byTarget))
        list.sort((x, y) => y.requestedAtUtc.localeCompare(x.requestedAtUtc));
      return byTarget;
    }));
  }

  requestApproval(action: FinanceAction, reason: string): Observable<ApiResponse<ApprovalDto>> {
    return this.api.post<ApprovalDto>('admin/approvals', {
      actionType: action.actionType,
      targetModule: 'payment',
      targetEntityType: action.targetEntityType,
      targetEntityId: action.targetId,
      proposalJson: JSON.stringify({ ...(action.proposal ?? {}), reason, ...(action.reasonField ? { [action.reasonField]: reason } : {}) }),
      currentJson: JSON.stringify(action.current),
      reason,
      riskLevel: action.amountMinor ? 'high' : 'medium',
      amountMinor: action.amountMinor ?? null,
      currency: action.currency ?? null
    });
  }
}

// ── Which approvals each record can request ──────────────────────────────────
// Only actions Payment exposes on /internal/v1 are offered (see ApprovalRouting in Admin).

const lower = (s: string | null | undefined) => (s ?? '').toLowerCase();

export function refundActions(r: AdminRefundDto): FinanceAction[] {
  if (['succeeded', 'captured', 'rejected', 'failed', 'canceled'].includes(lower(r.status))) return [];
  return [{
    actionType: 'refund.approve', label: 'Request approval', permission: 'payments.refund',
    title: 'Request refund approval',
    body: `Approving lets Payment post a refund of ${money(r.requestedAmount, r.currency)}. A second person must approve before anything is executed.`,
    targetEntityType: 'Refund', targetId: r.id, amountMinor: r.requestedAmount, currency: r.currency,
    current: { status: r.status, requestedAmount: r.requestedAmount, currency: r.currency }, tone: 'primary'
  }];
}

export function settlementActions(s: AdminSettlementDto): FinanceAction[] {
  const status = lower(s.status);
  const actions: FinanceAction[] = [];
  // Recalculating an Approved batch would silently undo its authorization, so only open batches qualify.
  if (['pending', 'calculated', 'failed'].includes(status)) {
    actions.push({
      actionType: 'settlement.recalculate', label: 'Request recalculation', permission: 'settlement.manage',
      title: 'Request settlement recalculation',
      body: `Once approved, Payment recomputes gross, fees and net for ${s.batchReference} from the ledger and sets the batch back to Calculated. No ledger entries are posted.`,
      targetEntityType: 'Settlement', targetId: s.id, currency: s.currency,
      proposal: { currency: s.currency },
      current: { status: s.status, netAmount: s.netAmount, currency: s.currency }, tone: 'primary'
    });
  }
  if (!['pending', 'calculated'].includes(status)) return actions;
  return [{
    actionType: 'settlement.approve', label: 'Request approval', permission: 'settlement.manage',
    title: 'Request settlement authorization',
    body: `Authorizing batch ${s.batchReference} creates a payable of ${money(s.netAmount, s.currency)}. It does not transfer funds; the payout is a separate step.`,
    targetEntityType: 'Settlement', targetId: s.id, amountMinor: s.netAmount, currency: s.currency,
    current: { status: s.status, netAmount: s.netAmount, currency: s.currency }, tone: 'primary'
  }, ...actions];
}

export function payoutActions(p: AdminPayoutDto): FinanceAction[] {
  const s = lower(p.status);
  const base = { permission: 'settlement.manage', targetEntityType: 'Payout' as const, targetId: p.id, currency: p.currency,
    current: { status: p.status, requiresComplianceHold: p.requiresComplianceHold, amount: p.amount } };
  const actions: FinanceAction[] = [];
  const onHold = p.requiresComplianceHold || s === 'pending_approval';

  if (s !== 'paid' && s !== 'canceled' && !p.requiresComplianceHold) {
    actions.push({ ...base, actionType: 'payout.hold', label: 'Request hold', tone: 'danger',
      title: 'Request compliance hold', body: 'Once approved, Payment holds this payout so it is not disbursed until released.' });
  }
  if (s !== 'paid' && onHold) {
    actions.push({ ...base, actionType: 'payout.release', label: 'Request release', tone: 'primary',
      title: 'Request release from hold', body: 'Once approved, Payment releases the hold and the payout can be disbursed.' });
  }
  if (['failed', 'pending', 'pending_approval'].includes(s)) {
    actions.push({ ...base, actionType: 'payout.retry', label: 'Request retry', amountMinor: p.amount, tone: 'primary',
      title: 'Request payout retry',
      body: `Once approved, Payment re-queues this ${money(p.amount, p.currency)} payout. Unknown provider outcomes are refused by Payment until the status is confirmed.` });
  }
  if (s === 'in_transit' || s === 'unknown') {
    actions.push({ ...base, actionType: 'payout.status_inquiry', label: 'Request status check', tone: 'primary',
      title: 'Request provider status check',
      body: 'Once approved, Payment asks the provider for the final outcome of this payout. Payment has no payout adapter registered yet, so the status may stay unchanged.' });
  }
  return actions;
}

export function reconciliationRunAction(providerCode: string, currency: string): FinanceAction {
  return {
    actionType: 'reconciliation.run', label: 'Request reconciliation run', permission: 'settlement.manage',
    title: 'Request reconciliation run',
    body: `Once approved, Payment runs matching on the latest pending ${providerCode || 'provider'} statement. Upload a statement first; Payment refuses the run when none is pending.`,
    targetEntityType: 'ReconciliationRun', targetId: null, currency,
    proposal: { providerCode: providerCode || null, currency },
    current: {}, tone: 'primary'
  };
}

export function exceptionActions(e: AdminReconciliationExceptionDto): FinanceAction[] {
  if (lower(e.exceptionStatus) === 'resolved' || lower(e.matchStatus) === 'matched') return [];
  return [{
    actionType: 'financial_exception.resolve', label: 'Request resolution', permission: 'settlement.manage',
    title: 'Request exception resolution',
    body: 'Once approved, Payment marks this exception resolved and records your note. It does not move money; post a ledger adjustment separately if the books need correcting.',
    targetEntityType: 'ReconciliationException', targetId: e.id,
    proposal: { resolution: 'resolved' }, reasonField: 'notes',
    current: { matchStatus: e.matchStatus, exceptionStatus: e.exceptionStatus, amountDiscrepancy: e.amountDiscrepancy }, tone: 'primary'
  }];
}

/**
 * Actions for a row of Payment's financial-exceptions queue. The queue mixes three kinds,
 * and Payment's resolve command only accepts reconciliation lines, so each kind maps to
 * the command Payment does accept for it.
 */
export function financialExceptionActions(e: AdminFinancialExceptionDto): FinanceAction[] {
  const status = lower(e.status);
  const current = { kind: e.kind, status: e.status };
  switch (lower(e.kind)) {
    case 'settlement_discrepancy': // e.id is the reconciliation line
      if (status === 'resolved' || status === 'matched') return [];
      return [{
        actionType: 'financial_exception.resolve', label: 'Request resolution', permission: 'settlement.manage',
        title: 'Request exception resolution',
        body: 'Once approved, Payment marks this discrepancy resolved and records your note. It does not move money; post a ledger adjustment separately if the books need correcting.',
        targetEntityType: 'ReconciliationException', targetId: e.id,
        proposal: { resolution: 'resolved' }, reasonField: 'notes', current, tone: 'primary'
      }];
    case 'provider_timeout_unknown_outcome': // e.id is the payout
      return [{
        actionType: 'payout.status_inquiry', label: 'Request status check', permission: 'settlement.manage',
        title: 'Request provider status check',
        body: 'The provider has not confirmed this payout. Once approved, Payment asks the provider for the final outcome. Do not retry until it is known.',
        targetEntityType: 'Payout', targetId: e.relatedId ?? e.id, current, tone: 'primary'
      }];
    case 'suspicious_payout': // e.id is the payout, held for compliance
      return [{
        actionType: 'payout.release', label: 'Request release', permission: 'settlement.manage',
        title: 'Request release from hold',
        body: 'This payout is on compliance hold. Once approved, Payment releases the hold and the payout can be disbursed.',
        targetEntityType: 'Payout', targetId: e.relatedId ?? e.id, current, tone: 'primary'
      }];
    default:
      return [];
  }
}

export interface LedgerAdjustmentDraft {
  debitAccountId: string;
  creditAccountId: string;
  amountMinor: number;
  currency: string;
  merchantId: string | null;
}

export function ledgerAdjustmentAction(d: LedgerAdjustmentDraft, debitName: string, creditName: string): FinanceAction {
  return {
    actionType: 'ledger.adjustment.post', label: 'Request adjustment', permission: 'payments.manage',
    title: 'Request ledger adjustment',
    body: `Once approved, Payment posts ${money(d.amountMinor, d.currency)}: debit ${debitName}, credit ${creditName}.`,
    targetEntityType: 'LedgerAccount', targetId: null, amountMinor: d.amountMinor, currency: d.currency,
    proposal: {
      debitAccountId: d.debitAccountId, creditAccountId: d.creditAccountId,
      amount: d.amountMinor, currency: d.currency, merchantId: d.merchantId
    },
    current: { debitAccountId: d.debitAccountId, creditAccountId: d.creditAccountId }, tone: 'primary'
  };
}
