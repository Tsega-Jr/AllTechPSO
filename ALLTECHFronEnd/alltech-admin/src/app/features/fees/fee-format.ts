import { CalculationType, FeeRuleDto, ProviderFeeRuleDto } from '../../shared/models/fees';

export { fmtDate, humanize, pillStatus, shortId } from '../approvals/approval-format';

// Permission sets mirror Admin.Api/Security/CallerClaims.cs (any one code is enough).
export const FEE_VIEW = ['fee_plans.view', 'configuration.view'];
export const FEE_EDIT = ['fee_plans.edit', 'configuration.edit'];
export const FEE_SUBMIT = ['fee_plans.submit', 'configuration.edit'];
export const FEE_ASSIGNMENTS_VIEW = ['fee_assignments.view', 'configuration.view', 'merchants.view'];
export const FEE_OVERRIDES = ['fee_overrides.manage', 'configuration.edit'];
export const PROVIDER_FEES = ['provider_fees.manage', 'configuration.edit'];
export const FEE_AUDIT = ['fee_plans.view', 'configuration.view', 'audit.view'];


export const ESTIMATE_NOTE = "Estimate only. Payment's fee engine is authoritative.";

export const TRANSACTION_TYPES = ['payment', 'refund', 'payout'] as const;
export const CALCULATION_TYPES: { value: CalculationType; label: string }[] = [
  { value: 'percentage', label: 'Percentage' },
  { value: 'fixed', label: 'Fixed amount' },
  { value: 'percentage_plus_fixed', label: 'Percentage + fixed' },
  { value: 'tiered', label: 'Tiered by amount' }
];
export const FEE_BEARERS = ['merchant', 'customer', 'split'] as const;
export const PAYMENT_METHODS = ['card', 'wallet', 'bank', 'telebirr', 'cbebirr', 'mpesa'];

// ── Unit conversion ─────────────────────────────────────────────────────────

/** 180 bps → 1.8 */
export function bpsToPercent(bps: number | null | undefined): number | null {
  return bps === null || bps === undefined ? null : bps / 100;
}

/** 1.8 → 180 bps (rounded to a whole basis point). */
export function percentToBps(percent: number | string | null | undefined): number | null {
  if (percent === null || percent === undefined || percent === '') return null;
  const n = Number(percent);
  return Number.isFinite(n) ? Math.round(n * 100) : null;
}

/** 200 minor → 2 */
export function minorToEtb(minor: number | null | undefined): number | null {
  return minor === null || minor === undefined ? null : minor / 100;
}

/** 2 → 200 minor */
export function etbToMinor(etb: number | string | null | undefined): number | null {
  if (etb === null || etb === undefined || etb === '') return null;
  const n = Number(etb);
  return Number.isFinite(n) ? Math.round(n * 100) : null;
}

export function fmtPercent(bps: number | null | undefined): string {
  const p = bpsToPercent(bps);
  return p === null ? '—' : `${trim(p)}%`;
}

export function fmtMoney(minor: number | null | undefined, currency = 'ETB'): string {
  const v = minorToEtb(minor);
  return v === null ? '—' : `${currency} ${trim(v)}`;
}

function trim(n: number): string {
  return Number.isInteger(n) ? String(n) : n.toFixed(2).replace(/0+$/, '').replace(/\.$/, '');
}

// ── Tiers ───────────────────────────────────────────────────────────────────

export interface Tier { upToMinor: number | null; percentageBps: number; }

export function parseTiers(json: string | null | undefined): Tier[] {
  if (!json) return [];
  try {
    const raw = JSON.parse(json) as { upToMinor?: number | null; percentageBps?: number }[];
    return Array.isArray(raw)
      ? raw.map(t => ({ upToMinor: t.upToMinor ?? null, percentageBps: Number(t.percentageBps ?? 0) }))
      : [];
  } catch {
    return [];
  }
}

export function serializeTiers(tiers: Tier[]): string {
  return JSON.stringify(tiers.map(t => ({ upToMinor: t.upToMinor, percentageBps: t.percentageBps })));
}

// ── Summaries & estimate ────────────────────────────────────────────────────

type RuleLike = Pick<FeeRuleDto, 'calculationType' | 'percentageBps' | 'fixedAmountMinor' | 'minFeeMinor' | 'maxFeeMinor'>
  & Partial<Pick<FeeRuleDto, 'tiers' | 'currency'>>;

/** "1.8% · min ETB 2 · max ETB 50" */
export function ruleSummary(rule: RuleLike | ProviderFeeRuleDto): string {
  const currency = ('currency' in rule && rule.currency) || 'ETB';
  let base: string;
  switch (rule.calculationType) {
    case 'fixed': base = fmtMoney(rule.fixedAmountMinor, currency); break;
    case 'percentage_plus_fixed': base = `${fmtPercent(rule.percentageBps)} + ${fmtMoney(rule.fixedAmountMinor, currency)}`; break;
    case 'tiered': {
      const tiers = parseTiers('tiers' in rule ? rule.tiers : null);
      base = tiers.length ? `Tiered ${tiers.map(t => fmtPercent(t.percentageBps)).join(' → ')}` : 'Tiered';
      break;
    }
    default: base = fmtPercent(rule.percentageBps);
  }
  const parts = [base];
  if (rule.minFeeMinor !== null && rule.minFeeMinor !== undefined) parts.push(`min ${fmtMoney(rule.minFeeMinor, currency)}`);
  if (rule.maxFeeMinor !== null && rule.maxFeeMinor !== undefined) parts.push(`max ${fmtMoney(rule.maxFeeMinor, currency)}`);
  return parts.join(' · ');
}

/**
 * Client-side estimate for the calculator. Tiered rules use the rate of the tier the
 * amount falls into. The result is clamped to the rule's min/max.
 */
export function estimateFee(rule: RuleLike, amountMinor: number): number {
  const amount = Math.max(0, Math.round(amountMinor));
  const pct = (bps: number | null | undefined) => Math.round((amount * (bps ?? 0)) / 10000);

  let fee: number;
  switch (rule.calculationType) {
    case 'fixed': fee = rule.fixedAmountMinor ?? 0; break;
    case 'percentage_plus_fixed': fee = pct(rule.percentageBps) + (rule.fixedAmountMinor ?? 0); break;
    case 'tiered': {
      const tiers = parseTiers(rule.tiers);
      const tier = tiers.find(t => t.upToMinor === null || amount <= t.upToMinor) ?? tiers[tiers.length - 1];
      fee = pct(tier?.percentageBps ?? rule.percentageBps);
      break;
    }
    default: fee = pct(rule.percentageBps);
  }

  if (rule.minFeeMinor !== null && rule.minFeeMinor !== undefined) fee = Math.max(fee, rule.minFeeMinor);
  if (rule.maxFeeMinor !== null && rule.maxFeeMinor !== undefined) fee = Math.min(fee, rule.maxFeeMinor);
  return fee;
}

export function ruleScope(rule: Pick<FeeRuleDto, 'transactionType' | 'paymentMethod' | 'providerCode' | 'currency'>): string {
  return [rule.transactionType, rule.paymentMethod ?? 'any method', rule.providerCode ?? 'any provider', rule.currency].join(' · ');
}

/** `<input type="datetime-local">` value (local time) → ISO UTC string. Empty means "not set". */
export function localInputToIso(value: string | null | undefined): string | null {
  if (!value) return null;
  const d = new Date(value);
  return Number.isNaN(d.getTime()) ? null : d.toISOString();
}

/** ISO UTC string → `<input type="datetime-local">` value in local time. */
export function isoToLocalInput(value: string | null | undefined): string {
  if (!value) return '';
  const d = new Date(value);
  if (Number.isNaN(d.getTime())) return '';
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}
