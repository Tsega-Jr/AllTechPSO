import { ApprovalDto } from '../../shared/models/approval';

// Formatting and status wording for the Financial Operations screens.
// Adapted from the UI prototype (prototype/format.ts, details.ts); nothing is imported from it.

export type Tone = 'good' | 'warn' | 'bad' | 'info' | 'muted';

/** Payment reports amounts in minor units (santim for ETB). */
export function money(minor: number | null | undefined, currency: string | null | undefined = 'ETB'): string {
  if (minor === null || minor === undefined) return '—';
  const major = minor / 100;
  return `${currency || 'ETB'} ${major.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;
}

export function when(value: string | null | undefined): string {
  if (!value) return '—';
  return new Date(value).toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' });
}

export function day(value: string | null | undefined): string {
  if (!value) return '—';
  return new Date(value).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' });
}

export function shortId(id: string | null | undefined): string {
  return id ? id.slice(0, 8) : '—';
}

/** "pending_approval" → "Pending approval", "PaidOut" → "Paid out". */
export function humanize(value: string | null | undefined): string {
  if (!value) return '—';
  const spaced = value.replace(/_/g, ' ').replace(/([a-z])([A-Z])/g, '$1 $2').toLowerCase();
  return spaced.charAt(0).toUpperCase() + spaced.slice(1);
}

const GOOD = ['succeeded', 'captured', 'paid', 'paidout', 'approved', 'applied', 'completed', 'settled', 'executed'];
const WARN = ['pending', 'pending_approval', 'held', 'on_hold', 'calculated', 'in_transit', 'processing', 'applying',
  'changes_requested', 'requires_action', 'dispatched'];
const BAD = ['failed', 'rejected', 'canceled', 'cancelled', 'rejected_by_owner', 'expired', 'dead', 'unknown',
  'execution failed', 'rejected by payment'];

export function toneFor(status: string | null | undefined): Tone {
  const s = (status ?? '').trim().toLowerCase();
  if (!s || s === '—' || s === 'none' || s === 'not_started') return 'muted';
  if (GOOD.includes(s)) return 'good';
  if (BAD.includes(s)) return 'bad';
  if (WARN.includes(s) || s.startsWith('pending')) return 'warn';
  return 'info';
}

/** Latest approval for a record, as one short phrase for the "Approval" column. */
export function approvalLabel(a: ApprovalDto | null | undefined): string {
  if (!a) return 'None';
  if (a.status === 'pending') return `Pending ${a.approvedCount}/${a.requiredApprovals}`;
  if (a.status === 'approved') {
    switch (a.executionState) {
      case 'applied': return 'Executed';
      case 'failed': return 'Execution failed';
      case 'rejected_by_owner': return 'Rejected by Payment';
      default: return 'Dispatched';
    }
  }
  return humanize(a.status);
}

export function approvalTone(a: ApprovalDto | null | undefined): Tone {
  if (!a) return 'muted';
  if (a.status === 'pending') return 'warn';
  if (a.status === 'approved') {
    if (a.executionState === 'applied') return 'good';
    if (a.executionState === 'failed' || a.executionState === 'rejected_by_owner') return 'bad';
    return 'info';
  }
  return a.status === 'rejected' ? 'bad' : 'muted';
}

export interface Banner { tone: 'info' | 'warn' | 'danger' | 'good'; text: string; }

/** Says which step a money record is really in. Approval and execution are different steps. */
export function bannerFor(kind: 'refund' | 'payout' | 'settlement', status: string, approval: ApprovalDto | null): Banner {
  const s = status.toLowerCase();
  if (approval?.status === 'approved' && (approval.executionState === 'failed' || approval.executionState === 'rejected_by_owner')) {
    return { tone: 'danger', text: `The approval was granted, then Payment did not apply it: ${approval.lastError ?? 'see the approval for details'}. Nothing has been executed.` };
  }
  if (approval?.status === 'pending') {
    return { tone: 'warn', text: `Waiting for approval (${approval.approvedCount}/${approval.requiredApprovals}). No call has been made to Payment yet.` };
  }
  if (approval?.status === 'approved' && approval.executionState === 'applying') {
    return { tone: 'info', text: approval.requiredApprovals === 0
      ? 'Sent to Payment without a second approver (allowed by policy). It is not complete until Payment applies it.'
      : 'Approved and queued for Payment. Approval alone is not a completed result.' };
  }
  switch (kind) {
    case 'refund':
      if (s === 'succeeded' || s === 'captured') return { tone: 'good', text: 'Succeeded: the refund was posted to the ledger by Payment.' };
      if (['failed', 'rejected', 'canceled'].includes(s)) return { tone: 'danger', text: `This refund is ${humanize(status).toLowerCase()} and will not be paid.` };
      return { tone: 'info', text: 'Requesting approval only authorizes the refund. It succeeds once Payment has posted it.' };
    case 'payout':
      if (s === 'paid') return { tone: 'good', text: 'Paid means the transfer completed. Approval happened earlier and is a different step.' };
      if (s === 'failed') return { tone: 'danger', text: 'The transfer failed. It is not paid.' };
      if (s === 'in_transit' || s === 'unknown') return { tone: 'warn', text: 'The provider outcome is not confirmed yet. Do not retry until the status is known.' };
      return { tone: 'info', text: 'A payout is a separate transfer from its settlement and can still fail.' };
    default:
      if (s === 'paidout') return { tone: 'good', text: 'Paid out: the payout for this batch completed.' };
      if (s === 'approved') return { tone: 'info', text: 'Authorized. Authorizing a batch creates the obligation; the payout is a separate transfer.' };
      if (s === 'failed') return { tone: 'danger', text: 'This settlement batch failed.' };
      return { tone: 'info', text: 'Authorizing this batch does not transfer funds. A payout is created afterwards.' };
  }
}

export interface Step { label: string; state: 'done' | 'current' | 'wait' | 'failed'; detail: string; }

/** Request → approval → dispatch → owner accepted → executed, from Admin's real approval state. */
export function stepperFor(a: ApprovalDto | null | undefined): Step[] | null {
  if (!a) return null;
  const created: Step = { label: 'Request created', state: 'done', detail: when(a.requestedAtUtc) };
  const labels = ['Approval granted', 'Dispatched to Payment', 'Payment accepted', 'Executed'];

  if (['rejected', 'cancelled', 'expired', 'changes_requested'].includes(a.status)) {
    return [created, ...labels.map((label, i) => ({
      label, state: (i === 0 ? 'failed' : 'wait') as Step['state'],
      detail: i === 0 ? humanize(a.status) : 'Stopped before execution.'
    }))];
  }
  if (a.status === 'pending') {
    return [created,
      { label: labels[0], state: 'current', detail: `Waiting for approvers (${a.approvedCount}/${a.requiredApprovals}).` },
      ...labels.slice(1).map(label => ({ label, state: 'wait' as const, detail: 'Not started.' }))];
  }

  const granted: Step = a.requiredApprovals === 0
    ? { label: 'No approval needed', state: 'done', detail: 'Policy runs this on submit.' }
    : { label: labels[0], state: 'done', detail: `${a.approvedCount}/${a.requiredApprovals} approvals` };
  switch (a.executionState) {
    case 'applied':
      return [created, granted,
        { label: labels[1], state: 'done', detail: 'Delivered.' },
        { label: labels[2], state: 'done', detail: 'Accepted.' },
        { label: labels[3], state: 'done', detail: 'Applied by Payment.' }];
    case 'rejected_by_owner':
      return [created, granted,
        { label: labels[1], state: 'done', detail: 'Delivered.' },
        { label: labels[2], state: 'failed', detail: a.lastError ?? 'Payment refused the action.' },
        { label: labels[3], state: 'wait', detail: 'Not executed.' }];
    case 'failed':
      return [created, granted,
        { label: labels[1], state: 'failed', detail: a.lastError ?? 'Payment could not be reached.' },
        { label: labels[2], state: 'wait', detail: 'Retry from the approval.' },
        { label: labels[3], state: 'wait', detail: 'Not executed.' }];
    default:
      return [created, granted,
        { label: labels[1], state: 'current', detail: 'Queued in the outbox.' },
        { label: labels[2], state: 'wait', detail: 'Pending.' },
        { label: labels[3], state: 'wait', detail: 'Pending.' }];
  }
}
