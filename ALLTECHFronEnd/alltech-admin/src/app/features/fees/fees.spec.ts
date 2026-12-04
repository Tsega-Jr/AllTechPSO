import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { FeePlanDto, FeePlanVersionDto, FeeRuleDto } from '../../shared/models/fees';
import { estimateFee, percentToBps, ruleSummary, etbToMinor } from './fee-format';
import { formToRequest, ruleToForm } from './fee-rule-editor';
import { FeePlans } from './fee-plans';
import { FeePlanDetail } from './fee-plan-detail';
import { MerchantFeeAssignments } from './merchant-fee-assignments';

const PLAN_ID = 'p0000000-0000-0000-0000-000000000001';
const DRAFT_ID = 'v0000000-0000-0000-0000-000000000002';
const ACTIVE_ID = 'v0000000-0000-0000-0000-000000000001';

function rule(overrides: Partial<FeeRuleDto> = {}): FeeRuleDto {
  return {
    id: 'r1', name: 'Card processing', transactionType: 'payment', paymentMethod: 'card', providerCode: null,
    currency: 'ETB', calculationType: 'percentage', percentageBps: 180, fixedAmountMinor: null,
    minFeeMinor: 200, maxFeeMinor: 5000, tiers: null, feeBearer: 'merchant', priority: 100,
    effectiveFromUtc: null, effectiveToUtc: null, status: 'active', ...overrides
  };
}

function version(id: string, status: FeePlanVersionDto['status'], n: number): FeePlanVersionDto {
  return {
    id, feePlanId: PLAN_ID, planCode: 'STANDARD_ETB', planName: 'Standard', versionNumber: n, basedOnVersionId: null,
    status, effectiveFromUtc: null, effectiveToUtc: null, changeSummary: null, createdBy: 'u', createdAtUtc: '2026-11-01T00:00:00Z',
    submittedBy: null, submittedAtUtc: null, approvedBy: null, approvedAtUtc: null, approvalRequestId: null, rowVersion: 3,
    rules: [rule()]
  };
}

function plan(): FeePlanDto {
  const summary = (v: FeePlanVersionDto) => ({
    id: v.id, feePlanId: PLAN_ID, versionNumber: v.versionNumber, status: v.status, effectiveFromUtc: null, effectiveToUtc: null,
    changeSummary: null, ruleCount: 1, createdBy: 'u', createdAtUtc: v.createdAtUtc, submittedBy: null, submittedAtUtc: null,
    approvedBy: null, approvedAtUtc: null, approvalRequestId: null, rowVersion: v.rowVersion
  });
  return {
    id: PLAN_ID, planCode: 'STANDARD_ETB', name: 'Standard', description: null, supportedCurrencies: ['ETB'],
    merchantCategories: [], internalNotes: null, status: 'active', createdBy: 'u', createdAtUtc: '2026-11-01T00:00:00Z',
    updatedAtUtc: null, versions: [summary(version(DRAFT_ID, 'draft', 2)), summary(version(ACTIVE_ID, 'active', 1))]
  };
}

function setup(component: unknown, route: unknown) {
  TestBed.configureTestingModule({
    imports: [component as never],
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideRouter([]),
      { provide: AuthService, useValue: { hasPermission: () => true, user: () => ({ id: 'me' }) } },
      { provide: ToastService, useValue: { success: jasmine.createSpy('success'), error: jasmine.createSpy('error') } },
      { provide: ActivatedRoute, useValue: route }
    ]
  });
  return TestBed.inject(HttpTestingController);
}

describe('fee-format', () => {
  it('converts percentages and ETB to bps and minor units', () => {
    expect(percentToBps(1.8)).toBe(180);
    expect(percentToBps('0.15')).toBe(15);
    expect(etbToMinor(2)).toBe(200);
    expect(etbToMinor('')).toBeNull();
  });

  it('estimates each calculation type with min/max clamping', () => {
    expect(estimateFee(rule(), 100_000)).toBe(1800);                     // 1.8% of ETB 1,000
    expect(estimateFee(rule(), 1_000)).toBe(200);                        // clamped to min ETB 2
    expect(estimateFee(rule(), 10_000_000)).toBe(5000);                  // clamped to max ETB 50
    expect(estimateFee(rule({ calculationType: 'fixed', percentageBps: null, fixedAmountMinor: 400, minFeeMinor: null, maxFeeMinor: null }), 99)).toBe(400);
    expect(estimateFee(rule({ calculationType: 'percentage_plus_fixed', percentageBps: 100, fixedAmountMinor: 300, minFeeMinor: null, maxFeeMinor: null }), 100_000)).toBe(1300);
    const tiered = rule({
      calculationType: 'tiered', percentageBps: 100, minFeeMinor: null, maxFeeMinor: null,
      tiers: '[{"upToMinor":100000,"percentageBps":140},{"upToMinor":null,"percentageBps":100}]'
    });
    expect(estimateFee(tiered, 50_000)).toBe(700);
    expect(estimateFee(tiered, 1_000_000)).toBe(10_000);
  });

  it('summarizes a rule for staff', () => {
    expect(ruleSummary(rule())).toBe('1.8% · min ETB 2 · max ETB 50');
  });
});

describe('Rule editor form', () => {
  it('round-trips a rule and sends bps / minor units', () => {
    const form = ruleToForm(rule(), 'ETB');
    expect(form.percent).toBe(1.8);
    expect(form.minEtb).toBe(2);
    form.percent = 1.5;
    form.maxEtb = 40;
    const body = formToRequest(form);
    expect(body.percentageBps).toBe(150);
    expect(body.minFeeMinor).toBe(200);
    expect(body.maxFeeMinor).toBe(4000);
    expect(body.fixedAmountMinor).toBeNull();
  });

  it('drops fields the calculation type does not use', () => {
    const form = ruleToForm(rule(), 'ETB');
    form.calculationType = 'fixed';
    form.fixedEtb = 4;
    const body = formToRequest(form);
    expect(body.percentageBps).toBeNull();
    expect(body.fixedAmountMinor).toBe(400);
  });
});

describe('Fee plans list', () => {
  it('renders plans from the API', async () => {
    const http = setup(FeePlans, {});
    await TestBed.compileComponents();
    const fixture = TestBed.createComponent(FeePlans);
    fixture.detectChanges();
    http.expectOne(r => r.url.endsWith('api/v1/admin/fees/plans')).flush({ success: true, data: [{
      id: PLAN_ID, planCode: 'STANDARD_ETB', name: 'Standard', description: null, status: 'active',
      supportedCurrencies: ['ETB'], latestVersionNumber: 2, latestVersionStatus: 'draft', activeVersionNumbers: [1],
      createdAtUtc: '2026-11-01T00:00:00Z', updatedAtUtc: null
    }] });
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('STANDARD_ETB');
    expect(fixture.nativeElement.textContent).toContain('V1');
    http.verify();
  });
});

describe('Fee plan detail', () => {
  async function create(selected: string) {
    const http = setup(FeePlanDetail, {
      snapshot: { paramMap: convertToParamMap({ id: PLAN_ID }), queryParamMap: convertToParamMap({ tab: 'rules' }) }
    });
    await TestBed.compileComponents();
    const fixture = TestBed.createComponent(FeePlanDetail);
    fixture.detectChanges();
    http.expectOne(r => r.url.endsWith(`fees/plans/${PLAN_ID}`)).flush({ success: true, data: plan() });
    // Draft auto-selected, plus the active version for the overview.
    http.expectOne(r => r.url.endsWith(`fees/versions/${DRAFT_ID}`)).flush({ success: true, data: version(DRAFT_ID, 'draft', 2) });
    http.expectOne(r => r.url.endsWith(`fees/versions/${ACTIVE_ID}`)).flush({ success: true, data: version(ACTIVE_ID, 'active', 1) });
    // Checks for an open suspend/reactivate request on the plan.
    http.expectOne(r => r.url.endsWith('admin/approvals') && r.params.get('status') === 'pending')
      .flush({ success: true, data: { items: [], totalCount: 0, page: 1, pageSize: 100, totalPages: 0 } });
    if (selected === ACTIVE_ID) {
      fixture.componentInstance.selectVersion(ACTIVE_ID);
      http.expectOne(r => r.url.endsWith(`fees/versions/${ACTIVE_ID}`)).flush({ success: true, data: version(ACTIVE_ID, 'active', 1) });
    }
    fixture.detectChanges();
    return { fixture, http };
  }

  const buttons = (el: HTMLElement) => (Array.from(el.querySelectorAll('button')) as HTMLButtonElement[]).map(b => b.textContent?.trim());

  it('shows edit controls on a draft version', async () => {
    const { fixture, http } = await create(DRAFT_ID);
    const labels = buttons(fixture.nativeElement);
    expect(labels).toContain('+ Add rule');
    expect(labels).toContain('Submit for approval');
    expect(labels).toContain('Edit');
    http.verify();
  });

  it('keeps an active version read-only', async () => {
    const { fixture, http } = await create(ACTIVE_ID);
    const labels = buttons(fixture.nativeElement);
    expect(labels).not.toContain('+ Add rule');
    expect(labels).not.toContain('Submit for approval');
    expect(fixture.nativeElement.textContent).toContain('Read-only');
    http.verify();
  });

  it('submits with the row version and opens the approval', async () => {
    const { fixture, http } = await create(DRAFT_ID);
    const router = TestBed.inject(Router);
    const nav = spyOn(router, 'navigate').and.resolveTo(true);
    const cmp = fixture.componentInstance;
    cmp.openSubmit();
    cmp.submitReason.set('Lower card pricing');
    cmp.submit();

    const req = http.expectOne(r => r.url.endsWith(`fees/versions/${DRAFT_ID}/submit`));
    expect(req.request.body.rowVersion).toBe(3);
    expect(req.request.body.reason).toBe('Lower card pricing');
    req.flush({ success: true, data: { id: 'approval-1' } });
    expect(nav).toHaveBeenCalledWith(['/approvals', 'approval-1']);
    http.verify();
  });
});

describe('Merchant fee assignments', () => {
  it('shows the owner-unavailable notice when Merchant.Api has no route', async () => {
    const http = setup(MerchantFeeAssignments, {});
    await TestBed.compileComponents();
    const fixture = TestBed.createComponent(MerchantFeeAssignments);
    fixture.detectChanges();
    http.expectOne(r => r.url.endsWith('fees/plans')).flush({ success: true, data: [] });
    http.expectOne(r => r.url.endsWith('fees/assignments'))
      .flush({ code: 'owner.unavailable' }, { status: 503, statusText: 'Service Unavailable' });
    fixture.detectChanges();
    expect(fixture.componentInstance.unavailable()).toBeTrue();
    expect(fixture.nativeElement.querySelector('app-owner-unavailable')).not.toBeNull();
    http.verify();
  });
});
