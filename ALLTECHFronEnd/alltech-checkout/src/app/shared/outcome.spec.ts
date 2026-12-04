import {
  outcomeForStatus,
  isTerminalStatus,
  routeForStatus,
  statusLabel,
  isLocallyExpired,
  remainingLabel,
  buildReturnUrl,
} from './outcome';
import { PaymentIntent } from './models/checkout.models';

/**
 * These tests guard the D3 seam: the single map between the backend status
 * vocabulary and checkout outcomes. When the canonical status model is decided
 * (DECISIONS D3), only outcome.ts changes — and these tests are how that change
 * stays honest.
 */

const baseIntent = (over: Partial<PaymentIntent> = {}): PaymentIntent => ({
  id: 'p1',
  merchantId: 'm-001',
  orderReference: 'ORD-ET-2026-089',
  title: 'Demo Merchant',
  amountMinorUnits: 25000,
  currency: 'ETB',
  preferredProvider: 'TELEBIRR',
  status: 2,
  returnUrl: '',
  createdAtUtc: new Date().toISOString(),
  expiresAtUtc: new Date().toISOString(),
  ...over,
});

describe('outcome mapping (D3 seam)', () => {
  it('maps terminal backend statuses to their outcome pages', () => {
    // Mirrors PaymentIntentStatus: Success=4, Failed=5, Expired=6, Cancelled=7
    expect(outcomeForStatus(4)).toBe('success');
    expect(outcomeForStatus(5)).toBe('failed');
    expect(outcomeForStatus(6)).toBe('expired');
    expect(outcomeForStatus(7)).toBe('failed');
  });

  it('maps non-terminal and unknown statuses to pending — never guesses', () => {
    expect(outcomeForStatus(1)).toBe('pending'); // Created
    expect(outcomeForStatus(2)).toBe('pending'); // Pending
    expect(outcomeForStatus(3)).toBe('pending'); // Processing
    expect(outcomeForStatus(99)).toBe('pending'); // unknown
  });

  it('maps the API text statuses (succeeded, canceled, ...) the same as the numeric codes', () => {
    expect(outcomeForStatus('succeeded')).toBe('success');
    expect(outcomeForStatus('failed')).toBe('failed');
    expect(outcomeForStatus('canceled')).toBe('failed');
    expect(outcomeForStatus('expired')).toBe('expired');
    expect(outcomeForStatus('created')).toBe('pending');
    expect(outcomeForStatus('pending')).toBe('pending');
    expect(outcomeForStatus('processing')).toBe('pending');
    expect(outcomeForStatus('something-new')).toBe('pending');
  });

  it('labels the API text statuses', () => {
    expect(statusLabel('succeeded')).toBe('Success');
    expect(statusLabel('canceled')).toBe('Cancelled');
    expect(statusLabel('something-new')).toContain('Unknown');
  });

  it('treats only non-pending outcomes as terminal', () => {
    expect(isTerminalStatus(4)).toBeTrue();
    expect(isTerminalStatus(5)).toBeTrue();
    expect(isTerminalStatus(6)).toBeTrue();
    expect(isTerminalStatus(2)).toBeFalse();
    expect(isTerminalStatus(99)).toBeFalse();
  });

  it('builds the status-verified route for the current status', () => {
    expect(routeForStatus(2, 'abc')).toBe('/pending/abc');
    expect(routeForStatus(4, 'abc')).toBe('/success/abc');
    expect(routeForStatus(5, 'abc')).toBe('/failed/abc');
    expect(routeForStatus(6, 'abc')).toBe('/expired/abc');
  });

  it('labels every known backend status and marks unknowns', () => {
    expect(statusLabel(2)).toBe('Pending');
    expect(statusLabel(3)).toBe('Processing');
    expect(statusLabel(4)).toBe('Success');
    expect(statusLabel(7)).toBe('Cancelled');
    expect(statusLabel(99)).toContain('Unknown');
  });
});

describe('expiry helpers', () => {
  it('detects local expiry against expiresAtUtc', () => {
    const past = baseIntent({ expiresAtUtc: new Date(Date.now() - 1000).toISOString() });
    const future = baseIntent({ expiresAtUtc: new Date(Date.now() + 60000).toISOString() });
    expect(isLocallyExpired(past)).toBeTrue();
    expect(isLocallyExpired(future)).toBeFalse();
  });

  it('formats the countdown as m:ss', () => {
    expect(remainingLabel(new Date(Date.now() + 65000).toISOString())).toBe('1:05');
    expect(remainingLabel(new Date(Date.now() - 5000).toISOString())).toBe('0:00');
  });
});

describe('merchant return redirect (CHK-01-T04, KI-13 resolved)', () => {
  it('returns null when the merchant supplied no return url', () => {
    expect(buildReturnUrl(baseIntent(), 4)).toBeNull();
  });

  it('prefers the backend-provided signed return url when present', () => {
    const intent = baseIntent({
      returnUrl: 'https://merchant.test/return',
      signedReturnUrl: 'https://merchant.test/return?paymentId=p1&status=succeeded&ts=1700000000&sig=abc123',
    });
    expect(buildReturnUrl(intent, 4)).toBe(
      'https://merchant.test/return?paymentId=p1&status=succeeded&ts=1700000000&sig=abc123');
  });

  it('falls back to the raw return url when no signed variant exists', () => {
    const intent = baseIntent({ returnUrl: 'https://merchant.test/return' });
    expect(buildReturnUrl(intent, 4)).toBe('https://merchant.test/return');
  });

  it('never invents a return url from nothing', () => {
    expect(buildReturnUrl(baseIntent({ signedReturnUrl: undefined }), 4)).toBeNull();
  });
});
