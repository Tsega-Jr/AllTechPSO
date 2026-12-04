import { Component, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../core/services/api.service';
import { ToastService } from '../../core/services/toast.service';
import { ApprovalDto } from '../../shared/models/approval';
import {
  PaymentRiskRuleDto, RiskBlocklistSubject, RiskRuleAction, RiskRuleConditions, RiskRuleDraft, RiskRuleType, RiskVelocitySubject
} from '../../shared/models/payment';
import { humanize } from '../finance/finance-format';
import { RISK_LIMITS, RISK_RULE_ACTIONS, RISK_RULE_TYPES, RiskService, draftErrors, draftFromRule } from './risk.service';

/**
 * Collects a risk rule and raises it as an approval ("risk.rule.create" or "risk.rule.update").
 * Nothing changes in Payment until a second person approves it.
 */
@Component({
  selector: 'app-risk-rule-dialog',
  standalone: true,
  imports: [FormsModule],
  template: `
    <div class="scrim" (click)="cancelled.emit()"></div>
    <div class="modal modal-lg" role="dialog" aria-modal="true" aria-labelledby="rr-title">
      <div class="modal-head">
        <h3 id="rr-title">{{ rule() ? 'Request rule change' : 'Propose risk rule' }}</h3>
        <button class="icon-btn" type="button" (click)="cancelled.emit()" aria-label="Close">✕</button>
      </div>
      <p class="confirm-text">
        Nothing changes now. The request goes to the approval queue; once another person with payments.manage approves it,
        Payment {{ rule() ? 'updates "' + rule()!.name + '"' : 'adds the rule' }}.
      </p>

      <div class="form-row" style="margin-top: 14px">
        <div class="field">
          <label for="rr-name">Name</label>
          <input id="rr-name" type="text" [maxLength]="L.nameMax" [ngModel]="name()" (ngModelChange)="name.set($event)" />
        </div>
        <div class="field">
          <label for="rr-priority">Priority (lower runs first)</label>
          <input id="rr-priority" type="number" [min]="L.priorityMin" [max]="L.priorityMax" step="1" [ngModel]="priority()" (ngModelChange)="priority.set(toInt($event))" />
        </div>
      </div>

      <div class="field">
        <label for="rr-desc">Description (optional)</label>
        <input id="rr-desc" type="text" [maxLength]="L.descriptionMax" [ngModel]="description()" (ngModelChange)="description.set($event)" />
      </div>

      <div class="form-row">
        <div class="field">
          <label for="rr-type">Rule type</label>
          <select id="rr-type" [ngModel]="ruleType()" (ngModelChange)="ruleType.set($event)">
            @for (t of ruleTypes; track t) { <option [value]="t">{{ humanize(t) }}</option> }
          </select>
        </div>
        <div class="field">
          <label for="rr-action">When it matches</label>
          <select id="rr-action" [ngModel]="action()" (ngModelChange)="action.set($event)">
            @for (a of actions; track a) { <option [value]="a">{{ a === 'decline' ? 'Decline the payment' : 'Flag for review' }}</option> }
          </select>
        </div>
      </div>

      <div class="form-row">
        <div class="field">
          <label for="rr-scope">Applies to</label>
          <select id="rr-scope" [ngModel]="scope()" (ngModelChange)="scope.set($event)">
            <option value="platform">All merchants</option>
            <option value="merchant">One merchant</option>
          </select>
        </div>
        @if (scope() === 'merchant') {
          <div class="field">
            <label for="rr-merchant">Merchant id</label>
            <input id="rr-merchant" type="text" placeholder="00000000-0000-0000-0000-000000000000" [ngModel]="merchantId()" (ngModelChange)="merchantId.set($event)" />
          </div>
        }
      </div>

      @switch (ruleType()) {
        @case ('amount_limit') {
          <div class="form-row">
            <div class="field">
              <label for="rr-cur">Currency</label>
              <select id="rr-cur" [ngModel]="currency()" (ngModelChange)="currency.set($event)">
                @for (c of currencies; track c) { <option [value]="c">{{ c }}</option> }
              </select>
            </div>
            <div class="field">
              <label for="rr-max">Match payments above ({{ currency() }})</label>
              <input id="rr-max" type="number" min="0.01" step="0.01" [ngModel]="maxAmount()" (ngModelChange)="maxAmount.set($event)" />
            </div>
          </div>
        }
        @case ('velocity') {
          <div class="form-row">
            <div class="field">
              <label for="rr-vsub">Count attempts per</label>
              <select id="rr-vsub" [ngModel]="velocitySubject()" (ngModelChange)="velocitySubject.set($event)">
                @for (s of velocitySubjects; track s) { <option [value]="s">{{ subjectLabel(s) }}</option> }
              </select>
            </div>
            <div class="field">
              <label for="rr-att">Match after more than … attempts</label>
              <input id="rr-att" type="number" min="1" [max]="L.attemptsMax" step="1" [ngModel]="maxAttempts()" (ngModelChange)="maxAttempts.set(toInt($event))" />
            </div>
          </div>
          <div class="form-row">
            <div class="field">
              <label for="rr-win">Within (minutes)</label>
              <input id="rr-win" type="number" min="1" max="1440" step="1" [ngModel]="windowMinutes()" (ngModelChange)="windowMinutes.set(toInt($event))" />
            </div>
            <div class="field">
              <label for="rr-vmax">Or total amount above (ETB, optional)</label>
              <input id="rr-vmax" type="number" min="0.01" step="0.01" [ngModel]="maxAmount()" (ngModelChange)="maxAmount.set($event)" />
            </div>
          </div>
        }
        @case ('blocklist') {
          <div class="field">
            <label for="rr-bsub">Block by</label>
            <select id="rr-bsub" [ngModel]="blocklistSubject()" (ngModelChange)="blocklistSubject.set($event)">
              @for (s of blocklistSubjects; track s) { <option [value]="s">{{ subjectLabel(s) }}</option> }
            </select>
          </div>
          <div class="field">
            <label for="rr-values">Values (one per line, up to {{ L.blocklistMax }})</label>
            <textarea id="rr-values" rows="4" [ngModel]="valuesText()" (ngModelChange)="valuesText.set($event)"></textarea>
          </div>
        }
      }

      <div class="field">
        <label for="rr-reason">Reason</label>
        <textarea id="rr-reason" rows="3" placeholder="At least 5 characters, e.g. the fraud pattern or ticket this addresses"
                  [ngModel]="reason()" (ngModelChange)="reason.set($event)"></textarea>
      </div>

      @if (touched() && errors().length) {
        <ul class="field-errors">@for (e of errors(); track e) { <li>{{ e }}</li> }</ul>
      }

      <div class="modal-foot">
        <button class="btn btn-ghost btn-sm" type="button" (click)="cancelled.emit()" [disabled]="busy()">Cancel</button>
        <button class="btn btn-primary btn-sm" type="button" [disabled]="busy()" (click)="send()">
          {{ busy() ? 'Submitting…' : 'Submit for approval' }}
        </button>
      </div>
    </div>
  `,
  styles: [`
    .field-errors { margin: 0 0 12px; padding-left: 18px; color: #b42318; font-size: 12.5px; }
    .form-row { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
    @media (max-width: 720px) { .form-row { grid-template-columns: 1fr; } }
  `]
})
export class RiskRuleDialog implements OnInit {
  private readonly risk = inject(RiskService);
  private readonly toast = inject(ToastService);

  /** The rule to change; null proposes a new one. */
  readonly rule = input<PaymentRiskRuleDto | null>(null);
  readonly submitted = output<ApprovalDto | null>();
  readonly cancelled = output<void>();

  readonly L = RISK_LIMITS;
  readonly humanize = humanize;
  readonly ruleTypes = RISK_RULE_TYPES;
  readonly actions = RISK_RULE_ACTIONS;
  readonly currencies = ['ETB', 'USD'];
  readonly velocitySubjects: RiskVelocitySubject[] = ['phone', 'email', 'ip', 'merchant'];
  readonly blocklistSubjects: RiskBlocklistSubject[] = ['ip', 'phone', 'email'];

  readonly name = signal('');
  readonly description = signal('');
  readonly priority = signal<number>(100);
  readonly ruleType = signal<RiskRuleType>('velocity');
  readonly action = signal<RiskRuleAction>('review');
  readonly scope = signal<'platform' | 'merchant'>('platform');
  readonly merchantId = signal('');
  readonly currency = signal('ETB');
  /** Major units as typed; converted to minor units in the draft. */
  readonly maxAmount = signal<number | null>(null);
  readonly velocitySubject = signal<RiskVelocitySubject>('phone');
  readonly maxAttempts = signal<number>(5);
  readonly windowMinutes = signal<number>(10);
  readonly blocklistSubject = signal<RiskBlocklistSubject>('ip');
  readonly valuesText = signal('');
  readonly reason = signal('');
  readonly touched = signal(false);
  readonly busy = signal(false);

  readonly draft = computed<RiskRuleDraft>(() => ({
    name: this.name().trim(),
    description: this.description().trim() || null,
    ruleType: this.ruleType(),
    action: this.action(),
    priority: this.priority(),
    merchantId: this.scope() === 'merchant' ? this.merchantId().trim() || null : null,
    conditions: this.conditions()
  }));

  readonly errors = computed(() => {
    const errors = draftErrors(this.draft());
    if (this.scope() === 'merchant' && !this.merchantId().trim()) errors.push('Enter the merchant id, or apply the rule to all merchants.');
    if (this.reason().trim().length < 5) errors.push('Reason must be at least 5 characters.');
    return errors;
  });

  ngOnInit(): void {
    const rule = this.rule();
    if (!rule) return;
    const d = draftFromRule(rule);
    this.name.set(d.name);
    this.description.set(d.description ?? '');
    this.priority.set(d.priority);
    this.ruleType.set(d.ruleType);
    this.action.set(d.action);
    this.scope.set(d.merchantId ? 'merchant' : 'platform');
    this.merchantId.set(d.merchantId ?? '');
    const c = d.conditions as unknown as Record<string, unknown>;
    if (d.ruleType === 'amount_limit') {
      this.currency.set(String(c['currency'] ?? 'ETB'));
      this.maxAmount.set(toMajor(c['maxAmount']));
    } else if (d.ruleType === 'velocity') {
      this.velocitySubject.set(c['subject'] as RiskVelocitySubject);
      this.maxAttempts.set(Number(c['maxAttempts']));
      this.windowMinutes.set(Math.max(1, Math.round(Number(c['windowSeconds']) / 60)));
      this.maxAmount.set(toMajor(c['maxAmount']));
    } else {
      this.blocklistSubject.set(c['subject'] as RiskBlocklistSubject);
      this.valuesText.set((c['values'] as string[]).join('\n'));
    }
  }

  subjectLabel(s: string): string {
    return s === 'ip' ? 'IP address' : s === 'phone' ? 'Phone number' : s === 'email' ? 'Email' : 'Merchant';
  }

  toInt(value: unknown): number {
    const n = Number(value);
    return Number.isFinite(n) ? Math.trunc(n) : NaN;
  }

  send(): void {
    this.touched.set(true);
    if (this.errors().length) return;
    const rule = this.rule();
    const reason = this.reason().trim();
    this.busy.set(true);
    (rule ? this.risk.proposeUpdate(rule, this.draft(), reason) : this.risk.proposeCreate(this.draft(), reason)).subscribe({
      next: r => {
        this.busy.set(false);
        this.toast.success('Submitted for approval. Payment applies it only after another person approves.', 'Approval requested');
        this.submitted.emit(r.data);
      },
      error: e => {
        this.busy.set(false);
        this.toast.error(ApiService.errorMessage(e));
      }
    });
  }

  private conditions(): RiskRuleConditions {
    const minor = toMinor(this.maxAmount());
    switch (this.ruleType()) {
      case 'amount_limit':
        return { maxAmount: minor ?? 0, currency: this.currency() };
      case 'blocklist':
        return {
          subject: this.blocklistSubject(),
          values: [...new Set(this.valuesText().split(/[\r\n,]+/).map(v => v.trim()).filter(Boolean))]
        };
      default:
        return {
          subject: this.velocitySubject(),
          maxAttempts: this.maxAttempts(),
          windowSeconds: Number.isFinite(this.windowMinutes()) ? this.windowMinutes() * 60 : NaN,
          maxAmount: minor
        };
    }
  }
}

function toMinor(major: number | null): number | null {
  const v = Number(major);
  return major === null || major === undefined || `${major}` === '' || !Number.isFinite(v) ? null : Math.round(v * 100);
}

function toMajor(minor: unknown): number | null {
  const v = Number(minor);
  return minor === null || minor === undefined || !Number.isFinite(v) || v <= 0 ? null : v / 100;
}
