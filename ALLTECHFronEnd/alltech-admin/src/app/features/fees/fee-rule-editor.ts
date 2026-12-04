import { Component, OnInit, computed, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { CalculationType, FeeBearer, FeeRuleDto, TransactionType, UpsertFeeRuleRequest } from '../../shared/models/fees';
import {
  CALCULATION_TYPES, ESTIMATE_NOTE, FEE_BEARERS, PAYMENT_METHODS, TRANSACTION_TYPES, Tier,
  bpsToPercent, estimateFee, etbToMinor, fmtMoney, isoToLocalInput, localInputToIso, minorToEtb,
  parseTiers, percentToBps, serializeTiers
} from './fee-format';

/** Form values as staff type them: percentages and ETB, not bps and minor units. */
export interface RuleForm {
  name: string;
  transactionType: TransactionType;
  paymentMethod: string;
  providerCode: string;
  currency: string;
  calculationType: CalculationType;
  percent: number | string | null;
  fixedEtb: number | string | null;
  minEtb: number | string | null;
  maxEtb: number | string | null;
  tiers: { upToEtb: number | string | null; percent: number | string | null }[];
  feeBearer: FeeBearer;
  priority: number | string;
  effectiveFrom: string;
  effectiveTo: string;
  active: boolean;
}

export function ruleToForm(rule: FeeRuleDto | null, currency: string): RuleForm {
  return {
    name: rule?.name ?? '',
    transactionType: rule?.transactionType ?? 'payment',
    paymentMethod: rule?.paymentMethod ?? '',
    providerCode: rule?.providerCode ?? '',
    currency: rule?.currency ?? currency,
    calculationType: rule?.calculationType ?? 'percentage',
    percent: bpsToPercent(rule?.percentageBps),
    fixedEtb: minorToEtb(rule?.fixedAmountMinor),
    minEtb: minorToEtb(rule?.minFeeMinor),
    maxEtb: minorToEtb(rule?.maxFeeMinor),
    tiers: parseTiers(rule?.tiers).map(t => ({ upToEtb: minorToEtb(t.upToMinor), percent: bpsToPercent(t.percentageBps) })),
    feeBearer: rule?.feeBearer ?? 'merchant',
    priority: rule?.priority ?? 100,
    effectiveFrom: isoToLocalInput(rule?.effectiveFromUtc),
    effectiveTo: isoToLocalInput(rule?.effectiveToUtc),
    active: (rule?.status ?? 'active') === 'active'
  };
}

/** Converts the form into the API body; only fields the calculation type uses are sent. */
export function formToRequest(f: RuleForm): UpsertFeeRuleRequest {
  const usesPercent = f.calculationType === 'percentage' || f.calculationType === 'percentage_plus_fixed';
  const usesFixed = f.calculationType === 'fixed' || f.calculationType === 'percentage_plus_fixed';
  const tiers: Tier[] = f.calculationType === 'tiered'
    ? f.tiers.map(t => ({ upToMinor: etbToMinor(t.upToEtb), percentageBps: percentToBps(t.percent) ?? 0 }))
    : [];

  return {
    name: f.name.trim(),
    transactionType: f.transactionType,
    paymentMethod: f.paymentMethod.trim() || null,
    providerCode: f.providerCode.trim() || null,
    currency: f.currency.trim().toUpperCase(),
    calculationType: f.calculationType,
    percentageBps: usesPercent ? percentToBps(f.percent)
      : f.calculationType === 'tiered' ? (tiers[tiers.length - 1]?.percentageBps ?? null) : null,
    fixedAmountMinor: usesFixed ? etbToMinor(f.fixedEtb) : null,
    minFeeMinor: etbToMinor(f.minEtb),
    maxFeeMinor: etbToMinor(f.maxEtb),
    tiers: f.calculationType === 'tiered' ? serializeTiers(tiers) : null,
    feeBearer: f.feeBearer,
    priority: Number(f.priority) || 100,
    effectiveFromUtc: localInputToIso(f.effectiveFrom),
    effectiveToUtc: localInputToIso(f.effectiveTo),
    status: f.active ? 'active' : 'inactive'
  };
}

@Component({
  selector: 'app-fee-rule-editor',
  standalone: true,
  imports: [FormsModule],
  templateUrl: './fee-rule-editor.html',
  styleUrl: './fees.scss'
})
export class FeeRuleEditor implements OnInit {
  readonly rule = input<FeeRuleDto | null>(null);
  readonly currency = input('ETB');
  readonly busy = input(false);
  readonly saved = output<UpsertFeeRuleRequest>();
  readonly cancelled = output<void>();

  readonly form = signal<RuleForm>(ruleToForm(null, 'ETB'));
  readonly sample = signal<number>(1000);

  readonly transactionTypes = TRANSACTION_TYPES;
  readonly calculationTypes = CALCULATION_TYPES;
  readonly feeBearers = FEE_BEARERS;
  readonly paymentMethods = PAYMENT_METHODS;
  readonly estimateNote = ESTIMATE_NOTE;
  readonly fmtMoney = fmtMoney;

  readonly request = computed(() => formToRequest(this.form()));
  readonly preview = computed(() => {
    const amount = etbToMinor(this.sample()) ?? 0;
    return estimateFee(this.request(), amount);
  });
  readonly canSave = computed(() => this.form().name.trim().length > 0 && this.form().currency.trim().length === 3);

  ngOnInit(): void {
    const f = ruleToForm(this.rule(), this.currency());
    if (f.calculationType === 'tiered' && f.tiers.length === 0) f.tiers = [{ upToEtb: null, percent: null }];
    this.form.set(f);
  }

  set<K extends keyof RuleForm>(key: K, value: RuleForm[K]): void {
    this.form.update(f => ({ ...f, [key]: value }));
    if (key === 'calculationType' && value === 'tiered' && this.form().tiers.length === 0) this.addTier();
  }

  addTier(): void {
    this.form.update(f => ({ ...f, tiers: [...f.tiers, { upToEtb: null, percent: null }] }));
  }

  setTier(index: number, key: 'upToEtb' | 'percent', value: number | string | null): void {
    this.form.update(f => ({ ...f, tiers: f.tiers.map((t, i) => (i === index ? { ...t, [key]: value } : t)) }));
  }

  removeTier(index: number): void {
    this.form.update(f => ({ ...f, tiers: f.tiers.filter((_, i) => i !== index) }));
  }

  save(): void {
    if (this.canSave()) this.saved.emit(this.request());
  }
}
