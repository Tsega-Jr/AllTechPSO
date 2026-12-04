import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { PaymentRiskRuleDto, RiskRuleDraft } from '../../shared/models/payment';
import { Risk } from './risk';
import { RiskService, describeConditions, draftErrors, draftFromRule } from './risk.service';

function rule(overrides: Partial<PaymentRiskRuleDto> = {}): PaymentRiskRuleDto {
  return {
    id: 'r1', name: 'Phone burst', description: null, ruleType: 'velocity', status: 'active', priority: 50,
    action: 'review', conditions: '{"subject":"phone","maxAttempts":5,"windowSeconds":600}', merchantId: null,
    createdAtUtc: '2026-11-01T00:00:00Z', ...overrides
  };
}

function draft(overrides: Partial<RiskRuleDraft> = {}): RiskRuleDraft {
  return {
    name: 'Block proxy', description: null, ruleType: 'blocklist', action: 'decline', priority: 10, merchantId: null,
    conditions: { subject: 'ip', values: ['10.0.0.99'] }, ...overrides
  };
}

describe('risk rule drafts', () => {
  it('accepts a valid rule of each type', () => {
    expect(draftErrors(draft())).toEqual([]);
    expect(draftErrors(draft({ ruleType: 'velocity', action: 'review', conditions: { subject: 'phone', maxAttempts: 5, windowSeconds: 600 } }))).toEqual([]);
    expect(draftErrors(draft({ ruleType: 'amount_limit', conditions: { maxAmount: 50_000_000, currency: 'ETB' } }))).toEqual([]);
  });

  it('explains what is wrong', () => {
    expect(draftErrors(draft({ name: ' ' }))).toContain('Name is required.');
    expect(draftErrors(draft({ priority: 0 })).join()).toContain('Priority');
    expect(draftErrors(draft({ merchantId: 'nope' })).join()).toContain('Merchant id');
    expect(draftErrors(draft({ conditions: { subject: 'ip', values: ['not-an-ip'] } })).join()).toContain('IP address');
    expect(draftErrors(draft({ conditions: { subject: 'ip', values: [] } })).join()).toContain('1 to 500');
    expect(draftErrors(draft({ ruleType: 'velocity', conditions: { subject: 'ip', maxAttempts: 5, windowSeconds: 30 } })).join()).toContain('Window');
    expect(draftErrors(draft({ ruleType: 'amount_limit', conditions: { maxAmount: 0, currency: 'ETB' } })).join()).toContain('Maximum amount');
  });

  it('turns a Payment rule into an editable draft, keeping only fields that still fit', () => {
    expect(draftFromRule(rule()).conditions).toEqual({ subject: 'phone', maxAttempts: 5, windowSeconds: 600, maxAmount: null });
    const legacy = draftFromRule(rule({ ruleType: 'blocklist_ip', action: 'step_up', conditions: '{"maxAttempts":3}' }));
    expect(legacy.ruleType).toBe('velocity');
    expect(legacy.action).toBe('review');
  });

  it('describes conditions in plain language and falls back to the raw JSON', () => {
    expect(describeConditions('velocity', rule().conditions)).toBe('More than 5 attempts per phone in 10 min');
    expect(describeConditions('blocklist', '{"subject":"ip","values":["a","b","c","d"]}')).toBe('Blocked ip: a, b, c +1 more');
    expect(describeConditions('blocklist_ip', '{"ip":"1.2.3.4"}')).toBe('{"ip":"1.2.3.4"}');
  });
});

describe('RiskService', () => {
  let service: RiskService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(RiskService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('raises a new rule as an approval for Payment without a target', () => {
    service.proposeCreate(draft(), 'Fraud ring on checkout').subscribe();
    const body = http.expectOne(r => r.url.endsWith('admin/approvals')).request.body;
    expect(body.actionType).toBe('risk.rule.create');
    expect(body.targetModule).toBe('payment');
    expect(body.targetEntityType).toBe('RiskRule');
    expect(body.targetEntityId).toBeNull();
    expect(body.riskLevel).toBe('high');
    expect(JSON.parse(body.proposalJson)).toEqual({ ...draft(), reason: 'Fraud ring on checkout' });
  });

  it('raises a status change against the rule with its current status for the diff', () => {
    service.proposeStatus(rule(), 'disabled', 'Too many false positives').subscribe();
    const body = http.expectOne(r => r.url.endsWith('admin/approvals')).request.body;
    expect(body.actionType).toBe('risk.rule.status_change');
    expect(body.targetEntityId).toBe('r1');
    expect(JSON.parse(body.proposalJson)).toEqual({ status: 'disabled', reason: 'Too many false positives' });
    expect(JSON.parse(body.currentJson)).toEqual({ status: 'active', name: 'Phone burst' });
  });

  it('reads rules from Payment\'s staff API, not the anonymous one', () => {
    service.rules().subscribe();
    const req = http.expectOne(r => r.url.endsWith('admin/risk/rules'));
    expect(req.request.url).not.toContain('payments/risk');
    req.flush({ success: true, data: [] });
  });
});

describe('Risk page', () => {
  function setup(permissions: string[]) {
    TestBed.configureTestingModule({
      imports: [Risk],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: AuthService, useValue: { hasPermission: (c: string) => permissions.includes(c) } },
        { provide: ToastService, useValue: { success: jasmine.createSpy('success'), error: jasmine.createSpy('error') } },
        { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: convertToParamMap({}) } } }
      ]
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(Risk);
    fixture.detectChanges();
    return { http, fixture };
  }

  function flushReads(http: HttpTestingController, commandsEnabled: boolean) {
    http.expectOne(r => r.url.endsWith('admin/risk/rules')).flush({ success: true, data: [rule()] });
    http.expectOne(r => r.url.endsWith('admin/risk/summary'))
      .flush({ success: true, data: { count: 1, totalAmount: 0, currency: 'ETB', byStatus: { active_rules: 1, open_cases: 0, open_alerts: 1 } } });
    http.expectOne(r => r.url.endsWith('admin/risk-rules/capabilities'))
      .flush({ success: true, data: { paymentCommandsEnabled: commandsEnabled, ruleTypes: [], actions: [] } });
    http.match(r => r.url.endsWith('admin/approvals')).forEach(r => r.flush({ success: true, data: { items: [], totalCount: 0, page: 1, pageSize: 100, totalPages: 1 } }));
  }

  function buttons(el: HTMLElement): HTMLButtonElement[] {
    return Array.from(el.querySelectorAll('button')).filter(b => /Propose rule|Request change|Request disable/.test(b.textContent ?? ''));
  }

  it('hides change actions from staff without payments.manage', () => {
    const { http, fixture } = setup(['payments.view']);
    flushReads(http, true);
    fixture.detectChanges();
    expect(buttons(fixture.nativeElement)).toEqual([]);
    expect(fixture.nativeElement.textContent).toContain('Phone burst');
    http.verify();
  });

  it('disables change actions until Payment releases its risk rule commands', () => {
    const { http, fixture } = setup(['payments.view', 'payments.manage']);
    flushReads(http, false);
    fixture.detectChanges();
    const found = buttons(fixture.nativeElement);
    expect(found.length).toBe(3);
    expect(found.every(b => b.disabled)).toBeTrue();
    http.verify();
  });

  it('enables change actions once Payment is ready', () => {
    const { http, fixture } = setup(['payments.view', 'payments.manage']);
    flushReads(http, true);
    fixture.detectChanges();
    expect(buttons(fixture.nativeElement).every(b => !b.disabled)).toBeTrue();
    http.verify();
  });
});
