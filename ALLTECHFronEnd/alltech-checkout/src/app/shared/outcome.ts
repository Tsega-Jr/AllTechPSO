import { PaymentIntent } from './models/checkout.models';

/**
 * The four customer-facing outcome pages (Team 3 plan CHK-01-T04).
 */
export type OutcomeKind = 'success' | 'failed' | 'pending' | 'expired';

/**
 * THE status-vocabulary seam.
 *
 * Single place that maps the backend payment status to a checkout outcome.
 * Backend values mirror `XPay.Payments.Infrastructure.Enums.PaymentIntentStatus`
 * (int-backed): Created=1, Pending=2, Processing=3, Success=4, Failed=5,
 * Expired=6, Cancelled=7.
 *
 * D3 (canonical status model) is still open — when the TL rules, ONLY this map
 * changes; pages, routing, polling and services stay untouched.
 */
/**
 * The API returns text statuses (e.g. "succeeded", "canceled") for intents, while the
 * numeric enum above is kept for older responses. Both map to the same outcomes.
 */
const TEXT_OUTCOMES: Record<string, OutcomeKind> = {
  created: 'pending',
  pending: 'pending',
  processing: 'pending',
  succeeded: 'success',
  success: 'success',
  failed: 'failed',
  canceled: 'failed',
  cancelled: 'failed',
  expired: 'expired',
};

const TEXT_LABELS: Record<string, string> = {
  created: 'Created',
  pending: 'Pending',
  processing: 'Processing',
  succeeded: 'Success',
  success: 'Success',
  failed: 'Failed',
  canceled: 'Cancelled',
  cancelled: 'Cancelled',
  expired: 'Expired',
};

function isNumericStatus(status: number | string): boolean {
  return typeof status === 'number' || /^\d+$/.test(status);
}

export function outcomeForStatus(status: number | string): OutcomeKind {
  if (!isNumericStatus(status)) {
    return TEXT_OUTCOMES[String(status).toLowerCase()] ?? 'pending';
  }
  const s = typeof status === 'string' ? parseInt(status, 10) : status;
  switch (s) {
    case 4: return 'success'; // Success
    case 5: return 'failed'; // Failed
    case 6: return 'expired'; // Expired
    case 7: return 'failed'; // Cancelled
    default: return 'pending'; // Created(1), Pending(2), Processing(3), unknown
  }
}

/** True when the outcome can no longer change (safe to stop polling). */
export function isTerminalStatus(status: number | string): boolean {
  return outcomeForStatus(status) !== 'pending';
}

export function outcomePath(kind: OutcomeKind, intentId: string): string {
  return `/${kind}/${intentId}`;
}

/** Route for whatever the current status says (status-verified redirects). */
export function routeForStatus(status: number | string, intentId: string): string {
  return outcomePath(outcomeForStatus(status), intentId);
}

export function statusLabel(status: number | string): string {
  if (!isNumericStatus(status)) {
    return TEXT_LABELS[String(status).toLowerCase()] ?? `Unknown (${status})`;
  }
  const s = typeof status === 'string' ? parseInt(status, 10) : status;
  switch (s) {
    case 1: return 'Created';
    case 2: return 'Pending';
    case 3: return 'Processing';
    case 4: return 'Success';
    case 5: return 'Failed';
    case 6: return 'Expired';
    case 7: return 'Cancelled';
    default: return `Unknown (${status})`;
  }
}

/**
 * Local expiry check against `expiresAtUtc` — the customer-facing countdown
 * source. The backend expiry worker remains authoritative; this keeps the UI
 * honest while the payment is still PENDING.
 */
export function isLocallyExpired(intent: PaymentIntent, now: number = Date.now()): boolean {
  if (!intent.expiresAtUtc) return false;
  const expiresAt = Date.parse(intent.expiresAtUtc);
  return Number.isFinite(expiresAt) && expiresAt <= now;
}

/** mm:ss countdown label from an expiry timestamp; '' when unknown. */
export function remainingLabel(expiresAtUtc: string | undefined, now: number = Date.now()): string {
  if (!expiresAtUtc) return '';
  const remaining = Date.parse(expiresAtUtc) - now;
  if (!Number.isFinite(remaining) || remaining <= 0) return '0:00';
  const minutes = Math.floor(remaining / 60000);
  const seconds = Math.floor((remaining % 60000) / 1000);
  return `${minutes}:${seconds.toString().padStart(2, '0')}`;
}

/**
 * Merchant return redirect (CHK-01-T04, KI-13 resolved).
 * Preferred: the backend-provided `signedReturnUrl` — the URL already carries
 * (paymentId, status, ts, sig) where sig = HMAC-SHA256("{paymentId}.{status}.{ts}")
 * keyed with the merchant signing secret. Merchants verify the signature and the
 * ±5-minute ts window server-side; never trust the browser.
 * Fallback: the raw returnUrl, only when the backend did not provide a signed
 * variant (legacy deploys / no terminal outcome yet).
 */
export function buildReturnUrl(intent: PaymentIntent, status: number | string): string | null {
  if (intent.signedReturnUrl) return intent.signedReturnUrl;
  if (!intent.returnUrl) return null;
  return intent.returnUrl;
}
