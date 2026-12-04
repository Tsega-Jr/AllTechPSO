import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { Approvals } from './approvals';
import { ApprovalDetail } from './approval-detail';
import { ApprovalPolicies } from './approval-policies';
import { ApprovalPolicyDetail } from './approval-policy-detail';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { ApprovalDto, ApprovalPolicyDto } from '../../shared/models/approval';
import { PermissionDto } from '../../shared/models/identity';
import { diffJson, executionNote } from './approval-format';

const ME = '11111111-1111-1111-1111-111111111111';
const OTHER = '22222222-2222-2222-2222-222222222222';

const CATALOG: PermissionDto[] = [
  { id: 'p1', code: 'configuration.edit', module: 'system', description: 'Edit configuration versions', isSystem: true },
  { id: 'p2', code: 'configuration.approve', module: 'system', description: 'Approve configuration versions', isSystem: true },
  { id: 'p3', code: 'settlement.manage', module: 'settlements', description: 'Manage settlements', isSystem: true },
  { id: 'p4', code: 'payments.refund', module: 'payments', description: 'Issue refunds', isSystem: true },
  { id: 'p5', code: 'payments.manage', module: 'payments', description: 'Manage payments', isSystem: true }
];

function approval(overrides: Partial<ApprovalDto> = {}): ApprovalDto {
  return {
    id: 'aaaaaaaa-0000-0000-0000-000000000001',
    actionType: 'fee.plan.activate',
    targetModule: 'admin',
    targetEntityType: 'FeePlanVersion',
    targetEntityId: 'bbbbbbbb-0000-0000-0000-000000000001',
    proposalJson: '{"planCode":"STANDARD_ETB","versionNumber":2,"rules":[{"percentageBps":150}]}',
    currentJson: '{"planCode":"STANDARD_ETB","versionNumber":1,"rules":[{"percentageBps":180}]}',
    riskLevel: 'high',
    amountMinor: null,
    currency: null,
    requestedBy: OTHER,
    requestedAtUtc: '2026-11-05T09:00:00Z',
    reason: 'Lower card fee',
    status: 'pending',
    expiresAtUtc: '2026-11-08T09:00:00Z',
    requiredApprovals: 1,
    executionState: 'not_started',
    lastError: null,
    ownerVersion: null,
    rowVersion: 0,
    decisions: [],
    priority: 'high',
    approvedCount: 0,
    policy: {
      actionType: 'fee.plan.activate', displayName: 'Fee plan version activation',
      proposerPermission: 'configuration.edit', approverPermission: 'configuration.approve',
      requiredApprovals: 1, amountThresholdMinor: null, expiryHours: 72, stepUpRequired: false, forbiddenSameRole: false
    },
    executionMode: 'admin_local',
    dispatchEndpoint: null,
    ...overrides
  };
}

function setup(component: unknown, route: Partial<ActivatedRoute>, permissions: string[]) {
  const authStub = {
    hasPermission: (code: string) => permissions.includes(code),
    user: () => ({ id: ME })
  };
  TestBed.configureTestingModule({
    imports: [component as never],
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideRouter([]),
      { provide: AuthService, useValue: authStub },
      { provide: ToastService, useValue: { success: jasmine.createSpy('success'), error: jasmine.createSpy('error') } },
      { provide: ActivatedRoute, useValue: route }
    ]
  });
  return TestBed.inject(HttpTestingController);
}

describe('Approvals queue', () => {
  let fixture: ComponentFixture<Approvals>;
  let httpMock: HttpTestingController;

  beforeEach(async () => {
    httpMock = setup(Approvals, { snapshot: { data: {}, queryParamMap: convertToParamMap({}) } as never }, ['admin.approval.read']);
    await TestBed.compileComponents();
    fixture = TestBed.createComponent(Approvals);
    fixture.detectChanges();
  });

  afterEach(() => httpMock.verify());

  it('loads pending approvals and KPI counts', () => {
    const summary = httpMock.expectOne(r => r.url.endsWith('api/v1/admin/approvals/summary'));
    summary.flush({ success: true, data: { pending: 3, approved: 5, rejected: 1, changesRequested: 0, cancelled: 0, expired: 0, executionFailed: 1, completed: 4, myOpenRequests: 0 } });

    const list = httpMock.expectOne(r => r.url.endsWith('api/v1/admin/approvals') && r.params.get('status') === 'pending');
    list.flush({ success: true, data: { items: [approval()], page: 1, pageSize: 20, totalCount: 1, totalPages: 1 } });
    fixture.detectChanges();

    const el: HTMLElement = fixture.nativeElement;
    expect(el.textContent).toContain('Fee plan version activation');
    expect(el.textContent).toContain('Execution failed');
    expect(el.querySelectorAll('.stat-card').length).toBe(6);
  });

  it('applies a KPI as a status + execution filter', () => {
    httpMock.expectOne(r => r.url.endsWith('summary')).flush({ success: true, data: { pending: 0, approved: 0, rejected: 0, changesRequested: 0, cancelled: 0, expired: 0, executionFailed: 2, completed: 0, myOpenRequests: 0 } });
    httpMock.expectOne(r => r.url.endsWith('api/v1/admin/approvals')).flush({ success: true, data: { items: [], page: 1, pageSize: 20, totalCount: 0, totalPages: 0 } });
    fixture.detectChanges();

    const failed = fixture.componentInstance.kpis().find(k => k.key === 'failed')!;
    fixture.componentInstance.applyKpi(failed);

    const req = httpMock.expectOne(r => r.url.endsWith('api/v1/admin/approvals'));
    expect(req.request.params.get('status')).toBe('approved');
    expect(req.request.params.get('executionState')).toBe('failed');
    req.flush({ success: true, data: { items: [], page: 1, pageSize: 20, totalCount: 0, totalPages: 0 } });
  });
});

describe('My requests', () => {
  it('requests only my approvals and skips the summary', async () => {
    const httpMock = setup(Approvals, { snapshot: { data: { mine: true }, queryParamMap: convertToParamMap({}) } as never }, ['admin.approval.read']);
    await TestBed.compileComponents();
    const fixture = TestBed.createComponent(Approvals);
    fixture.detectChanges();

    httpMock.expectNone(r => r.url.endsWith('summary'));
    const req = httpMock.expectOne(r => r.url.endsWith('api/v1/admin/approvals'));
    expect(req.request.params.get('mine')).toBe('true');
    expect(req.request.params.has('status')).toBeFalse();
    req.flush({ success: true, data: { items: [], page: 1, pageSize: 20, totalCount: 0, totalPages: 0 } });
    httpMock.verify();
  });
});

describe('Approval detail', () => {
  async function create(a: ApprovalDto, permissions: string[]) {
    const httpMock = setup(ApprovalDetail,
      { snapshot: { paramMap: convertToParamMap({ id: a.id }) } as never }, permissions);
    await TestBed.compileComponents();
    const fixture = TestBed.createComponent(ApprovalDetail);
    fixture.detectChanges();
    httpMock.expectOne(r => r.url.endsWith(`api/v1/admin/approvals/${a.id}`)).flush({ success: true, data: a });
    fixture.detectChanges();
    return { fixture, httpMock };
  }

  it('shows the before/after diff of changed fields', async () => {
    const { fixture, httpMock } = await create(approval(), ['configuration.approve']);
    const rows = Array.from(fixture.nativeElement.querySelectorAll('.diff-table tbody tr')) as HTMLElement[];
    expect(rows.length).toBe(2);
    expect(rows.map(r => r.textContent)).toContain(jasmine.stringMatching('rules\\[1\\]\\.percentageBps\\s*180\\s*150'));
    httpMock.verify();
  });

  it('disables Approve on my own request', async () => {
    const { fixture, httpMock } = await create(approval({ requestedBy: ME }), ['configuration.approve']);
    const approve = (Array.from(fixture.nativeElement.querySelectorAll('button')) as HTMLButtonElement[])
      .find(b => b.textContent?.trim() === 'Approve')!;
    expect(approve.disabled).toBeTrue();
    expect(approve.title).toContain('Someone else must approve');
    httpMock.verify();
  });

  it('blocks approval when the policy permission is missing', async () => {
    const { fixture, httpMock } = await create(approval(), ['admin.approval.read']);
    expect(fixture.componentInstance.approveBlockedReason()).toContain('configuration.approve');
    httpMock.verify();
  });

  it('posts the decision with the row version', async () => {
    const { fixture, httpMock } = await create(approval({ rowVersion: 4 }), ['configuration.approve']);
    const cmp = fixture.componentInstance;
    cmp.start('request-changes');
    cmp.reason.set('Card fee too low');
    cmp.submit();

    const req = httpMock.expectOne(r => r.url.endsWith('/request-changes'));
    expect(req.request.body).toEqual({ reason: 'Card fee too low', rowVersion: 4 });
    req.flush({ success: true, data: approval({ status: 'changes_requested', rowVersion: 5 }) });
    expect(cmp.approval()!.status).toBe('changes_requested');
    httpMock.verify();
  });
});

describe('Approval policies', () => {
  it('lists policies and filters by module', async () => {
    const httpMock = setup(ApprovalPolicies, {}, ['admin.approval.read']);
    await TestBed.compileComponents();
    const fixture = TestBed.createComponent(ApprovalPolicies);
    fixture.detectChanges();

    const policies: ApprovalPolicyDto[] = [
      { actionType: 'fee.plan.activate', displayName: 'Fee plan version activation', targetModule: 'admin', description: null,
        proposerPermission: 'configuration.edit', approverPermission: 'configuration.approve', requiredApprovals: 1,
        amountThresholdMinor: null, expiryHours: 72, stepUpRequired: false, forbiddenSameRole: false, isActive: true,
        updatedAtUtc: null, updatedBy: null, rowVersion: 0, pendingChangeApprovalId: null },
      { actionType: 'refund.approve', displayName: 'Refund approval', targetModule: 'payment', description: null,
        proposerPermission: 'payments.refund', approverPermission: 'payments.manage', requiredApprovals: 1,
        amountThresholdMinor: 10000000, expiryHours: 24, stepUpRequired: false, forbiddenSameRole: false, isActive: true,
        updatedAtUtc: null, updatedBy: null, rowVersion: 0, pendingChangeApprovalId: 'x' }
    ];
    httpMock.expectOne(r => r.url.endsWith('api/v1/permissions')).flush({ success: true, data: CATALOG });
    httpMock.expectOne(r => r.url.endsWith('api/v1/admin/approval-policies')).flush({ success: true, data: policies });
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelectorAll('tbody tr').length).toBe(2);
    expect(fixture.nativeElement.textContent).toContain('change pending');
    expect(fixture.nativeElement.textContent).toContain('Approve configuration versions');

    fixture.componentInstance.module.set('payment');
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelectorAll('tbody tr').length).toBe(1);
    httpMock.verify();
  });
});

describe('Approval policy editor', () => {
  const policy: ApprovalPolicyDto = {
    actionType: 'payout.hold', displayName: 'Payout hold', targetModule: 'payment', description: null,
    proposerPermission: 'settlement.manage', approverPermission: 'settlement.manage', requiredApprovals: 1,
    amountThresholdMinor: null, expiryHours: 24, stepUpRequired: false, forbiddenSameRole: false, isActive: true,
    updatedAtUtc: null, updatedBy: null, rowVersion: 3, pendingChangeApprovalId: null
  };

  async function open(catalog: 'ok' | 'forbidden') {
    const httpMock = setup(ApprovalPolicyDetail,
      { snapshot: { paramMap: convertToParamMap({ actionType: 'payout.hold' }) } as never }, ['configuration.edit']);
    await TestBed.compileComponents();
    const fixture = TestBed.createComponent(ApprovalPolicyDetail);
    fixture.detectChanges();
    const perms = httpMock.expectOne(r => r.url.endsWith('api/v1/permissions'));
    if (catalog === 'ok') perms.flush({ success: true, data: CATALOG });
    else perms.flush({ success: false }, { status: 403, statusText: 'Forbidden' });
    httpMock.expectOne(r => r.url.endsWith('approval-policies/payout.hold')).flush({ success: true, data: policy });
    fixture.detectChanges();
    return { fixture, cmp: fixture.componentInstance, httpMock };
  }

  it('offers catalog permissions by description and blocks unknown codes', async () => {
    const { fixture, cmp, httpMock } = await open('ok');
    expect(fixture.nativeElement.textContent).toContain('Manage settlements');
    expect(fixture.nativeElement.textContent).not.toContain('runs as soon as it is submitted');

    cmp.startEdit();
    cmp.reason.set('Holds need a second look');
    fixture.detectChanges();
    const options = Array.from(fixture.nativeElement.querySelectorAll('#pp-proposer option') as NodeListOf<HTMLOptionElement>)
      .map(o => o.textContent!.trim());
    expect(options).toContain('Manage settlements · settlement.manage');
    expect(cmp.canSubmit()).toBeTrue();

    cmp.proposer.set('settlement.mange');
    fixture.detectChanges();
    expect(cmp.canSubmit()).toBeFalse();
    expect(fixture.nativeElement.textContent).toContain('Not in permission catalog: settlement.mange');
    httpMock.verify();
  });

  it('never allows fewer than 1 required approver (maker-checker)', async () => {
    const { fixture, cmp, httpMock } = await open('ok');
    cmp.startEdit();
    cmp.reason.set('Try to drop the approver');
    fixture.detectChanges();
    expect(cmp.canSubmit()).toBeTrue();

    cmp.required.set(0);
    fixture.detectChanges();
    expect(cmp.requiredValid()).toBeFalse();
    expect(cmp.canSubmit()).toBeFalse();
    expect(fixture.nativeElement.textContent).toContain('needs at least 1 approver');
    expect(fixture.nativeElement.querySelector('#pp-required').getAttribute('min')).toBe('1');

    cmp.required.set(6);
    expect(cmp.canSubmit()).toBeFalse();
    httpMock.verify();
  });

  it('falls back to a text field with a warning when the catalog is not readable', async () => {
    const { fixture, cmp, httpMock } = await open('forbidden');
    cmp.startEdit();
    cmp.reason.set('Typed by hand');
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('input#pp-proposer')).not.toBeNull();
    expect(fixture.nativeElement.textContent).toContain('you need permissions.view');
    expect(cmp.canSubmit()).toBeTrue();
    httpMock.verify();
  });
});

describe('approval-format', () => {
  it('flags only changed fields in the diff', () => {
    const rows = diffJson('{"a":1,"b":{"c":2}}', '{"a":1,"b":{"c":3},"d":true}');
    expect(rows.filter(r => r.changed).map(r => r.field)).toEqual(['b.c', 'd']);
  });

  it('never calls an applying approval a success', () => {
    expect(executionNote(approval({ status: 'approved', executionState: 'applying', executionMode: 'owner_dispatch' })))
      .toContain('not a success');
  });
});
