import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
import { ApiResponse } from '../../shared/models/api-response';
import { ApprovalDto, PagedApprovals } from '../../shared/models/approval';
import { PagedResult } from '../../shared/models/identity';
import {
  AdminDisputeDto, AdminFinancialSummaryDto, AdminRiskAlertDto, BlocklistConditions, PaymentRiskRuleDto, RiskRuleAction,
  RiskRuleCapabilitiesDto, RiskRuleDraft, RiskRuleType, VelocityConditions
} from '../../shared/models/payment';
import { money } from '../finance/finance-format';

export type RiskActionType = 'risk.rule.create' | 'risk.rule.update' | 'risk.rule.status_change';

export const RISK_RULE_TYPES: RiskRuleType[] = ['amount_limit', 'velocity', 'blocklist'];
export const RISK_RULE_ACTIONS: RiskRuleAction[] = ['decline', 'review'];
/** Permission the risk-rule approval policies require to propose (and approve). */
export const RISK_PROPOSE_PERMISSION = 'payments.manage';

/** Limits mirrored from Admin's RiskRuleProposalValidator; the server re-checks every one. */
export const RISK_LIMITS = {
  nameMax: 128, descriptionMax: 500, priorityMin: 1, priorityMax: 1000,
  windowMin: 60, windowMax: 86_400, attemptsMax: 100_000, blocklistMax: 500, blocklistValueMax: 256
} as const;

/**
 * Risk rules are stored and enforced by Payment. Reads come from Payment's staff API;
 * every change is raised as an Admin approval that the outbox delivers to Payment.
 */
@Injectable({ providedIn: 'root' })
export class RiskService {
  private readonly api = inject(ApiService);

  rules(): Observable<ApiResponse<PaymentRiskRuleDto[]>> { return this.api.get<PaymentRiskRuleDto[]>('admin/risk/rules'); }
  summary(): Observable<ApiResponse<AdminFinancialSummaryDto>> { return this.api.get<AdminFinancialSummaryDto>('admin/risk/summary'); }
  capabilities(): Observable<ApiResponse<RiskRuleCapabilitiesDto>> {
    return this.api.get<RiskRuleCapabilitiesDto>('admin/risk-rules/capabilities');
  }

  alerts(page: number, pageSize: number): Observable<ApiResponse<PagedResult<AdminRiskAlertDto>>> {
    return this.api.get<PagedResult<AdminRiskAlertDto>>('admin/risk/alerts', { pageNumber: page, pageSize });
  }

  investigations(page: number, pageSize: number): Observable<ApiResponse<PagedResult<AdminDisputeDto>>> {
    return this.api.get<PagedResult<AdminDisputeDto>>('admin/risk/investigations', { pageNumber: page, pageSize });
  }

  /** Risk-rule approvals per rule id, newest first. */
  approvalsFor(ruleIds: string[]): Observable<Record<string, ApprovalDto[]>> {
    return this.api.get<PagedApprovals>('admin/approvals', {
      targetEntityIds: [...new Set(ruleIds)].slice(0, 100).join(','),
      actionTypePrefix: 'risk.rule.',
      pageSize: 100
    }).pipe(map(r => {
      const byRule: Record<string, ApprovalDto[]> = {};
      for (const a of r.data?.items ?? []) {
        if (a.targetEntityId) (byRule[a.targetEntityId] ??= []).push(a);
      }
      for (const list of Object.values(byRule)) list.sort((x, y) => y.requestedAtUtc.localeCompare(x.requestedAtUtc));
      return byRule;
    }));
  }

  /** New rules have no id yet, so they are listed by action type instead. */
  pendingCreations(): Observable<ApprovalDto[]> {
    return this.api.get<PagedApprovals>('admin/approvals', { actionType: 'risk.rule.create', status: 'pending', pageSize: 50 })
      .pipe(map(r => r.data?.items ?? []));
  }

  proposeCreate(draft: RiskRuleDraft, reason: string): Observable<ApiResponse<ApprovalDto>> {
    return this.request('risk.rule.create', null, { ...draft }, {}, reason);
  }

  proposeUpdate(rule: PaymentRiskRuleDto, draft: RiskRuleDraft, reason: string): Observable<ApiResponse<ApprovalDto>> {
    return this.request('risk.rule.update', rule.id, { ...draft }, currentOf(rule), reason);
  }

  proposeStatus(rule: PaymentRiskRuleDto, status: 'active' | 'disabled', reason: string): Observable<ApiResponse<ApprovalDto>> {
    return this.request('risk.rule.status_change', rule.id, { status }, { status: rule.status, name: rule.name }, reason);
  }

  private request(actionType: RiskActionType, ruleId: string | null, proposal: object, current: object, reason: string) {
    return this.api.post<ApprovalDto>('admin/approvals', {
      actionType,
      targetModule: 'payment',
      targetEntityType: 'RiskRule',
      targetEntityId: ruleId,
      proposalJson: JSON.stringify({ ...proposal, reason }),
      currentJson: JSON.stringify(current),
      reason,
      riskLevel: 'high'
    });
  }
}

/** The rule as Payment holds it, for the approval's before/after comparison. */
function currentOf(rule: PaymentRiskRuleDto): Record<string, unknown> {
  return {
    name: rule.name, description: rule.description, ruleType: rule.ruleType, action: rule.action,
    priority: rule.priority, merchantId: rule.merchantId, status: rule.status, conditions: parseConditions(rule.conditions)
  };
}

export function parseConditions(raw: string | null | undefined): Record<string, unknown> {
  try {
    const value = raw ? JSON.parse(raw) : {};
    return value && typeof value === 'object' && !Array.isArray(value) ? value : {};
  } catch {
    return {};
  }
}

/** A rule as an editable draft. Rules Payment created in an older shape keep only the fields that still fit. */
export function draftFromRule(rule: PaymentRiskRuleDto): RiskRuleDraft {
  const c = parseConditions(rule.conditions);
  const ruleType = (RISK_RULE_TYPES as string[]).includes(rule.ruleType) ? rule.ruleType as RiskRuleType : 'velocity';
  const action = (RISK_RULE_ACTIONS as string[]).includes(rule.action) ? rule.action as RiskRuleAction : 'review';
  return {
    name: rule.name,
    description: rule.description,
    ruleType,
    action,
    priority: rule.priority,
    merchantId: rule.merchantId,
    conditions: ruleType === 'amount_limit'
      ? { maxAmount: num(c['maxAmount']) ?? 0, currency: typeof c['currency'] === 'string' ? c['currency'] : 'ETB' }
      : ruleType === 'blocklist'
        ? { subject: oneOf(c['subject'], ['ip', 'phone', 'email'], 'ip'), values: Array.isArray(c['values']) ? c['values'].map(String) : [] }
        : {
            subject: oneOf(c['subject'], ['ip', 'phone', 'email', 'merchant'], 'phone'),
            maxAttempts: num(c['maxAttempts']) ?? 5,
            windowSeconds: num(c['windowSeconds']) ?? 600,
            maxAmount: num(c['maxAmount'])
          }
  };
}

/** Plain-language summary of a rule's conditions, falling back to the raw JSON. */
export function describeConditions(ruleType: string, raw: string | null | undefined): string {
  const c = parseConditions(raw);
  switch (ruleType) {
    case 'amount_limit':
      return num(c['maxAmount']) ? `Amount above ${money(num(c['maxAmount']), String(c['currency'] ?? 'ETB'))}` : raw ?? '—';
    case 'velocity': {
      const v = c as Partial<VelocityConditions>;
      if (!v.maxAttempts || !v.windowSeconds) break;
      const cap = v.maxAmount ? ` or ${money(v.maxAmount, 'ETB')}` : '';
      return `More than ${v.maxAttempts} attempts${cap} per ${v.subject ?? 'subject'} in ${duration(v.windowSeconds)}`;
    }
    case 'blocklist': {
      const b = c as Partial<BlocklistConditions>;
      if (!Array.isArray(b.values)) break;
      const shown = b.values.slice(0, 3).join(', ');
      return `Blocked ${b.subject ?? 'value'}: ${shown}${b.values.length > 3 ? ` +${b.values.length - 3} more` : ''}`;
    }
  }
  return raw && raw !== '{}' ? raw : '—';
}

export function duration(seconds: number): string {
  if (seconds % 3600 === 0) return `${seconds / 3600} h`;
  if (seconds % 60 === 0) return `${seconds / 60} min`;
  return `${seconds} s`;
}

/** Client-side copy of the server's checks, so the form can explain what is wrong before submitting. */
export function draftErrors(d: RiskRuleDraft): string[] {
  const errors: string[] = [];
  const L = RISK_LIMITS;
  if (!d.name.trim()) errors.push('Name is required.');
  else if (d.name.trim().length > L.nameMax) errors.push(`Name must be at most ${L.nameMax} characters.`);
  if ((d.description ?? '').length > L.descriptionMax) errors.push(`Description must be at most ${L.descriptionMax} characters.`);
  if (!Number.isInteger(d.priority) || d.priority < L.priorityMin || d.priority > L.priorityMax)
    errors.push(`Priority must be a whole number from ${L.priorityMin} to ${L.priorityMax}.`);
  if (d.merchantId && !/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(d.merchantId))
    errors.push('Merchant id must be a valid id, or empty for a platform-wide rule.');

  switch (d.ruleType) {
    case 'amount_limit': {
      const c = d.conditions as AmountLimitLike;
      if (!(c.maxAmount > 0)) errors.push('Maximum amount must be greater than zero.');
      if (!/^[A-Za-z]{3}$/.test(c.currency ?? '')) errors.push('Currency must be a 3-letter code.');
      break;
    }
    case 'velocity': {
      const c = d.conditions as VelocityConditions;
      if (!Number.isInteger(c.maxAttempts) || c.maxAttempts < 1 || c.maxAttempts > L.attemptsMax)
        errors.push(`Maximum attempts must be from 1 to ${L.attemptsMax}.`);
      if (!Number.isInteger(c.windowSeconds) || c.windowSeconds < L.windowMin || c.windowSeconds > L.windowMax)
        errors.push(`Window must be from ${L.windowMin} to ${L.windowMax} seconds.`);
      if (c.maxAmount !== null && c.maxAmount !== undefined && !(c.maxAmount > 0))
        errors.push('Maximum amount must be greater than zero when set.');
      break;
    }
    case 'blocklist': {
      const c = d.conditions as BlocklistConditions;
      if (!c.values.length || c.values.length > L.blocklistMax) errors.push(`List 1 to ${L.blocklistMax} values.`);
      else if (c.values.some(v => !v.trim() || v.length > L.blocklistValueMax))
        errors.push(`Each value must be non-empty and at most ${L.blocklistValueMax} characters.`);
      else if (c.subject === 'ip' && c.values.some(v => !isIp(v.trim()))) errors.push('Every value must be a valid IP address.');
      break;
    }
  }
  return errors;
}

type AmountLimitLike = { maxAmount: number; currency: string };

function isIp(v: string): boolean {
  const v4 = /^(25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)(\.(25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)){3}$/;
  return v4.test(v) || (v.includes(':') && /^[0-9a-f:.]+$/i.test(v));
}

function num(v: unknown): number | null {
  const n = typeof v === 'number' ? v : typeof v === 'string' && v.trim() ? Number(v) : NaN;
  return Number.isFinite(n) ? n : null;
}

function oneOf<T extends string>(v: unknown, allowed: T[], fallback: T): T {
  return typeof v === 'string' && (allowed as string[]).includes(v) ? v as T : fallback;
}
