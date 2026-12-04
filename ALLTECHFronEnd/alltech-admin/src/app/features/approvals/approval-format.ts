import { ApprovalDto, ExecutionMode } from '../../shared/models/approval';

/** Permissions that open the Approvals & Workflows module (any one is enough). */
export const APPROVAL_ACCESS = [
  'admin.approval.read',
  'admin.approval.decide',
  'configuration.view',
  'configuration.approve',
  'merchants.approve',
  // Payment staff: their approval policies decide what they may request or approve.
  'payments.refund',
  'payments.manage',
  'settlement.manage'
];

/** Permissions that let a user attempt a decision. The approval policy still decides per request. */
export const APPROVAL_DECIDE = ['admin.approval.decide', 'admin.approval.read', 'configuration.approve', 'merchants.approve'];

const ACTION_LABELS: Record<string, string> = {
  'merchant.application.approve': 'Merchant application approval',
  'merchant.activate': 'Merchant activation',
  'merchant.reinstate': 'Merchant reinstatement',
  'merchant.suspend': 'Merchant suspension',
  'merchant.settings.increase_limit': 'Merchant limit increase',
  'merchant.settlement_account.change': 'Settlement account change',
  'provider.config.live_change': 'Provider live configuration',
  'provider.availability.change': 'Provider availability',
  'routing.rule.publish': 'Routing rule publish',
  'fee.plan.activate': 'Fee plan version activation',
  'fee.plan.suspend': 'Fee plan suspension',
  'fee.plan.reinstate': 'Fee plan reactivation',
  'fee.override.create': 'Merchant fee override',
  'provider_fee.schedule.activate': 'Provider cost schedule',
  'approval.policy.change': 'Approval policy change',
  'refund.approve': 'Refund approval',
  'settlement.approve': 'Settlement approval',
  'ledger.adjustment.post': 'Ledger adjustment',
  'payout.hold': 'Payout hold',
  'payout.release': 'Payout release',
  'payout.retry': 'Payout retry',
  'payout.status_inquiry': 'Payout status check',
  'settlement.recalculate': 'Settlement recalculation',
  'reconciliation.run': 'Reconciliation run',
  'financial_exception.resolve': 'Exception resolution',
  'risk.rule.create': 'Risk rule creation',
  'risk.rule.update': 'Risk rule change',
  'risk.rule.status_change': 'Risk rule enable/disable',
  'flag.change_prod': 'Production feature flag'
};

export function actionLabel(code: string): string {
  return ACTION_LABELS[code] ?? code.replace(/\./g, ' › ').replace(/_/g, ' ');
}

export function humanize(value: string | null | undefined): string {
  if (!value) return '—';
  return value.replace(/_/g, ' ');
}

export function fmtDate(value: string | null | undefined): string {
  if (!value) return '—';
  const d = new Date(value);
  if (Number.isNaN(d.getTime())) return '—';
  return d.toLocaleString('en-GB', {
    day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit'
  });
}

export function fmtAmount(minor: number | null | undefined, currency: string | null | undefined): string {
  if (minor === null || minor === undefined) return '—';
  return `${currency ?? 'ETB'} ${(minor / 100).toLocaleString('en-US', { minimumFractionDigits: 2 })}`;
}

export function shortId(id: string | null | undefined): string {
  return id ? id.slice(0, 8) : '—';
}

/** Maps API values onto the global .status-pill palette. */
export function pillStatus(value: string | null | undefined): string {
  switch (value) {
    case 'pending': case 'applying': case 'not_started': case 'retrying': case 'scheduled': case 'medium':
      return 'pending_approval';
    case 'approved': case 'applied': case 'delivered': case 'low':
      return 'active';
    case 'rejected': case 'failed': case 'rejected_by_owner': case 'dead': case 'critical':
      return 'failed';
    case 'changes_requested': case 'high':
      return 'warning';
    case 'cancelled': case 'expired':
      return 'Cancelled';
    default:
      return value ?? 'Unknown';
  }
}

export function modeLabel(mode: ExecutionMode): string {
  switch (mode) {
    case 'admin_local': return 'Applied in Admin';
    case 'owner_sync': return 'Direct owner call';
    default: return 'Outbox dispatch';
  }
}

/** Honest one-liner about what the approval did; never presents dispatch as success. */
export function executionNote(a: ApprovalDto): string {
  if (a.status === 'pending') return `Waiting for ${a.requiredApprovals - a.approvedCount} more approval(s). Nothing has been executed.`;
  if (a.status === 'changes_requested') return 'The approver asked for changes. The requester must edit and resubmit.';
  if (a.status !== 'approved') return 'Closed without approval. Nothing was executed.';
  switch (a.executionState) {
    case 'applied':
      return a.executionMode === 'admin_local'
        ? 'Applied inside Admin. Fee changes are not yet synced to Payment.'
        : 'The owner service confirmed the change.';
    case 'applying':
      return 'Approval granted and dispatched. The owner service has not confirmed yet; this is not a success.';
    case 'failed':
      return a.lastError ? `Execution failed: ${a.lastError}` : 'Execution failed.';
    case 'rejected_by_owner':
      return `The owner service refused the change${a.lastError ? `: ${a.lastError}` : '.'}`;
    default:
      return 'Not dispatched.';
  }
}

export interface DiffRow { field: string; before: string; after: string; changed: boolean; }

/** Flat before/after comparison of the proposal and current snapshots. */
export function diffJson(currentJson: string, proposalJson: string): DiffRow[] {
  const before = flatten(parse(currentJson));
  const after = flatten(parse(proposalJson));
  const keys = Array.from(new Set([...Object.keys(before), ...Object.keys(after)]));
  return keys.map(field => {
    const b = before[field] ?? '—';
    const a = after[field] ?? '—';
    return { field, before: b, after: a, changed: a !== b };
  });
}

export function prettyJson(raw: string | null | undefined): string {
  if (!raw) return '';
  try { return JSON.stringify(JSON.parse(raw), null, 2); } catch { return raw; }
}

function parse(raw: string): unknown {
  try { return raw ? JSON.parse(raw) : {}; } catch { return { value: raw }; }
}

function flatten(value: unknown, prefix = '', out: Record<string, string> = {}): Record<string, string> {
  if (value === null || value === undefined) {
    if (prefix) out[prefix] = '—';
    return out;
  }
  if (Array.isArray(value)) {
    if (value.length === 0 && prefix) out[prefix] = '[]';
    value.forEach((item, i) => flatten(item, `${prefix}[${i + 1}]`, out));
    return out;
  }
  if (typeof value === 'object') {
    const entries = Object.entries(value as Record<string, unknown>);
    if (entries.length === 0 && prefix) out[prefix] = '{}';
    for (const [k, v] of entries) flatten(v, prefix ? `${prefix}.${k}` : k, out);
    return out;
  }
  out[prefix || 'value'] = String(value);
  return out;
}
