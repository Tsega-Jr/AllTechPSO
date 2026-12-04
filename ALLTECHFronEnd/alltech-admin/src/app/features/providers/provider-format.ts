import {
  IntegrationStatus,
  ProviderCapabilityDto,
  ProviderCapabilityType,
  ProviderIntegrationDto,
  ProviderType
} from '../../shared/models/provider';
import { Tone } from '../finance/finance-format';

// Wording and rules for the Providers screens (ADM-03-T03).
// Payment owns the provider data; Admin only reads it and raises changes.

export const PROVIDERS_VIEW = 'providers.view';
export const PROVIDERS_CONFIGURE = 'providers.configure';

export const AVAILABILITY_ACTION = 'provider.availability.change';
export const LIVE_CONFIG_ACTION = 'provider.config.live_change';

export interface SupportedAdapter {
  code: string;
  name: string;
  type: ProviderType;
}

/**
 * Providers that have a payment adapter in the Payment module. Only these can be
 * registered or configured; any other provider needs backend integration work first.
 * Mirrors the IProviderAdapter implementations until Payment exposes a catalog API.
 */
export const SUPPORTED_ADAPTERS: readonly SupportedAdapter[] = [
  { code: 'AWASH', name: 'Awash Bank', type: 'Bank' },
  { code: 'CBEBIRR', name: 'CBE Birr', type: 'MobileMoney' },
  { code: 'CYBERSOURCE', name: 'Cybersource', type: 'Card' },
  { code: 'MPESA', name: 'M-Pesa', type: 'MobileMoney' },
  { code: 'TELEBIRR', name: 'telebirr', type: 'MobileMoney' },
  { code: 'MOCK', name: 'Mock provider', type: 'MobileMoney' }
];

export function isSupportedAdapter(code: string | null | undefined): boolean {
  const normalized = (code ?? '').trim().toUpperCase();
  return SUPPORTED_ADAPTERS.some(a => a.code === normalized);
}

const TYPE_LABELS: Record<ProviderType, string> = {
  MobileMoney: 'Wallet',
  Bank: 'Bank',
  Card: 'Card'
};

export function typeLabel(type: ProviderType | string | null | undefined): string {
  if (!type) return '—';
  return TYPE_LABELS[type as ProviderType] ?? String(type);
}

const STATUS_TONES: Record<IntegrationStatus, Tone> = {
  Active: 'good',
  Degraded: 'warn',
  Maintenance: 'warn',
  Inactive: 'muted',
  Error: 'bad'
};

export function statusTone(status: IntegrationStatus | string | null | undefined): Tone {
  return STATUS_TONES[status as IntegrationStatus] ?? 'info';
}

export interface CapabilityRow {
  capability: ProviderCapabilityType;
  label: string;
  /** One of the four flags the task asks for: payment, refund, payout, inquiry. */
  core: boolean;
  /** null when Payment has no row for this capability yet. */
  enabled: boolean | null;
}

const CAPABILITIES: readonly { capability: ProviderCapabilityType; label: string; core: boolean }[] = [
  { capability: 'Payment', label: 'Payment', core: true },
  { capability: 'Refund', label: 'Refund', core: true },
  { capability: 'Payout', label: 'Payout', core: true },
  { capability: 'PaymentStatusQuery', label: 'Inquiry (payment status)', core: true },
  { capability: 'Webhook', label: 'Webhook', core: false },
  { capability: 'BalanceQuery', label: 'Balance inquiry', core: false }
];

/** Every capability in a fixed order, merged with the flags Payment returned. */
export function capabilityRows(rows: ProviderCapabilityDto[]): CapabilityRow[] {
  return CAPABILITIES.map(c => {
    const match = rows.find(r => r.capability === c.capability);
    return { ...c, enabled: match ? match.isEnabled : null };
  });
}

export function percent(fraction: number | null | undefined): string {
  if (fraction === null || fraction === undefined) return '—';
  return `${(fraction * 100).toLocaleString('en-US', { maximumFractionDigits: 1 })}%`;
}

export interface AvailabilityAction {
  target: IntegrationStatus;
  label: string;
  title: string;
  body: string;
  tone: 'primary' | 'danger';
  /** Why the action cannot be requested right now, if it cannot. */
  blockedReason: string | null;
}

/**
 * Availability changes affect routing, so every one goes through the
 * provider.availability.change approval.
 */
export function availabilityActions(p: ProviderIntegrationDto): AvailabilityAction[] {
  const actions: AvailabilityAction[] = [];

  if (p.status !== 'Active') {
    let blockedReason: string | null = null;
    if (!isSupportedAdapter(p.providerCode)) {
      blockedReason = 'Payment has no adapter for this provider, so it cannot process payments.';
    } else if (!p.isConfigured) {
      blockedReason = 'Mark the provider as configured before activating it.';
    }
    actions.push({
      target: 'Active',
      label: 'Activate',
      title: `Activate ${p.displayName}`,
      body: 'Once approved, Payment starts routing payments to this provider.',
      tone: 'primary',
      blockedReason
    });
  }

  if (p.status === 'Active' || p.status === 'Degraded') {
    actions.push({
      target: 'Maintenance',
      label: 'Put in maintenance',
      title: `Put ${p.displayName} in maintenance`,
      body: 'Once approved, Payment stops routing new payments to this provider until it is activated again.',
      tone: 'primary',
      blockedReason: null
    });
  }

  if (p.status !== 'Inactive') {
    actions.push({
      target: 'Inactive',
      label: 'Deactivate',
      title: `Deactivate ${p.displayName}`,
      body: 'Once approved, Payment stops routing payments to this provider.',
      tone: 'danger',
      blockedReason: null
    });
  }

  return actions;
}

/**
 * Inactive providers carry no traffic, so configuration saves directly. Any other state
 * may be live, so the change goes through the provider.config.live_change approval.
 */
export function configurationNeedsApproval(p: ProviderIntegrationDto): boolean {
  return p.status !== 'Inactive';
}

/** True when the value is an absolute http(s) URL, the rule Payment applies to BaseUrl. */
export function isAbsoluteUrl(value: string): boolean {
  try {
    const url = new URL(value);
    return url.protocol === 'http:' || url.protocol === 'https:';
  } catch {
    return false;
  }
}
