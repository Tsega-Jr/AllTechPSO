import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting, HttpTestingController } from '@angular/common/http/testing';
import { ActivatedRoute, provideRouter, Router, convertToParamMap } from '@angular/router';
import { BehaviorSubject } from 'rxjs';
import { MerchantDetail } from './merchant-detail';
import { MerchantStateService } from './merchant-state.service';
import { AuthService } from '../../core/services/auth.service';
import { AdminMerchantProfileDto, MerchantStatus, MerchantRiskTier, LegalEntityType } from '../../shared/models/admin';

describe('MerchantDetail Component', () => {
  let fixture: ComponentFixture<MerchantDetail>;
  let component: MerchantDetail;
  let httpMock: HttpTestingController;
  let router: Router;
  let stateService: MerchantStateService;

  const paramMap$ = new BehaviorSubject(convertToParamMap({ id: 'm-123' }));
  const queryParamMap$ = new BehaviorSubject(convertToParamMap({ tab: 'overview' }));

  const mockProfile: AdminMerchantProfileDto = {
    id: 'm-123',
    name: 'Acme Trade PLC',
    legalName: 'Acme Trade Private Limited Company',
    tradingName: 'Acme Store',
    tin: '0012345678',
    status: MerchantStatus.UnderReview,
    riskTier: MerchantRiskTier.Standard,
    legalEntityType: LegalEntityType.PrivateLimitedCompany,
    registrationNumber: 'REG-998877',
    businessSector: 'Retail',
    physicalAddress: 'Bole Subcity, Woreda 03, Addis Ababa',
    website: 'https://acmetrade.et',
    defaultCurrency: 'ETB',
    country: 'ET',
    settlementCurrency: 'ETB',
    maskedSupportPhone: '+251 91 122 3344',
    maskedSupportEmail: 's***@acme.et',
    hierarchy: {
      parentMerchantId: null,
      parentMerchantName: null,
      childMerchants: []
    },
    createdAtUtc: '2026-01-10T10:00:00Z',
    activatedAtUtc: null,
    suspendedAtUtc: null,
    closedAtUtc: null
  };

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [MerchantDetail],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: AuthService, useValue: { hasPermission: () => true } },
        {
          provide: ActivatedRoute,
          useValue: {
            paramMap: paramMap$.asObservable(),
            queryParamMap: queryParamMap$.asObservable(),
            snapshot: {
              paramMap: paramMap$.value,
              queryParamMap: queryParamMap$.value
            }
          }
        }
      ]
    }).compileComponents();

    httpMock = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
    stateService = TestBed.inject(MerchantStateService);
    stateService.setState({ page: 2, search: 'Acme', statusFilter: 'UnderReview' });

    fixture = TestBed.createComponent(MerchantDetail);
    component = fixture.componentInstance;
  });

  function flushDocuments(docs: { status: string }[] = []): void {
    const docsReq = httpMock.expectOne(r => r.url.includes('api/v1/admin/merchants/m-123/documents'));
    expect(docsReq.request.method).toBe('GET');
    docsReq.flush({ success: true, data: docs });
  }

  function initWithDocuments(docs: { status: string }[], profile: AdminMerchantProfileDto = mockProfile): void {
    fixture.detectChanges();
    httpMock.expectOne(r => r.url.endsWith('api/v1/admin/merchants/m-123')).flush({ success: true, data: profile });
    flushDocuments(docs);
  }

  function initProfile(): void {
    initWithDocuments([]);
  }

  afterEach(() => {
    httpMock.verify();
  });

  it('should initialize and load the merchant profile without calling the missing risk-flags route', () => {
    fixture.detectChanges();

    const profileReq = httpMock.expectOne(r => r.url.includes('api/v1/admin/merchants/m-123'));
    expect(profileReq.request.method).toBe('GET');
    profileReq.flush({ success: true, data: mockProfile });
    flushDocuments();

    httpMock.expectNone(r => r.url.includes('/risk-flags'));
    expect(component.profile()).toEqual(mockProfile);
    expect(component.displayName(component.profile())).toBe('Acme Trade Private Limited Company');
  });

  it('goBack should navigate to /merchants preserving state filters', () => {
    fixture.detectChanges();
    const profileReq = httpMock.expectOne(r => r.url.includes('api/v1/admin/merchants/m-123'));
    profileReq.flush({ success: true, data: mockProfile });
    flushDocuments();

    const navigateSpy = spyOn(router, 'navigate');
    component.goBack();

    expect(navigateSpy).toHaveBeenCalledWith(['/merchants'], {
      queryParams: {
        page: 2,
        search: 'Acme',
        status: 'UnderReview'
      }
    });
  });

  it('setTab should update activeTab and trigger appropriate endpoint', () => {
    fixture.detectChanges();
    const profileReq = httpMock.expectOne(r => r.url.includes('api/v1/admin/merchants/m-123'));
    profileReq.flush({ success: true, data: mockProfile });
    flushDocuments();

    component.setTab('users');
    expect(component.activeTab()).toBe('users');

    const usersReq = httpMock.expectOne(r => r.url.includes('api/v1/admin/merchants/m-123/users'));
    expect(usersReq.request.method).toBe('GET');
    usersReq.flush({
      success: true,
      data: [{ id: 'u-1', merchantId: 'm-123', fullName: 'Abebe Bikila', role: 'Admin', status: 'Active', maskedEmail: 'a***@acme.et', maskedPhone: '+251911***' }]
    });

    expect(component.opsUsers().length).toBe(1);
  });

  it('requestAction should set confirmAction modal context', () => {
    fixture.detectChanges();
    const profileReq = httpMock.expectOne(r => r.url.includes('api/v1/admin/merchants/m-123'));
    profileReq.flush({ success: true, data: mockProfile });
    flushDocuments();

    component.requestAction('start-review');
    expect(component.confirmAction()).toBeTruthy();
    expect(component.confirmAction()?.action).toBe('start-review');
  });

  it('setTab should activate actions tab', () => {
    fixture.detectChanges();
    const profileReq = httpMock.expectOne(r => r.url.includes('api/v1/admin/merchants/m-123'));
    profileReq.flush({ success: true, data: mockProfile });
    flushDocuments();

    component.setTab('actions');
    expect(component.activeTab()).toBe('actions');
  });

  it('blocks approval while KYB is under review (documents pending)', () => {
    initWithDocuments([{ status: 'Verified' }, { status: 'Pending' }]);

    expect(component.isApprovalBlockedByKyb()).toBeTrue();
    component.requestAction('approve');
    expect(component.confirmAction()).toBeNull();
  });

  it('blocks approval while KYB is under review (no documents, application under review)', () => {
    initWithDocuments([]);

    expect(component.isApprovalBlockedByKyb()).toBeTrue();
  });

  it('allows approval once all KYB documents are verified', () => {
    initWithDocuments([{ status: 'Verified' }, { status: 'Verified' }]);

    expect(component.isApprovalBlockedByKyb()).toBeFalse();
    component.requestAction('approve');
    expect(component.confirmAction()?.action).toBe('approve');
  });

  it('re-approves a rejected merchant with the re-approval reason', () => {
    initWithDocuments([{ status: 'Verified' }], { ...mockProfile, status: MerchantStatus.Rejected });

    expect(component.canApproveApplication(MerchantStatus.Rejected)).toBeTrue();
    component.requestAction('approve');
    expect(component.confirmAction()?.title).toBe('Re-approve Application');

    component.executeAction();
    const approveReq = httpMock.expectOne(r => r.url.endsWith('api/v1/admin/merchants/m-123/approve'));
    expect(approveReq.request.method).toBe('POST');
    expect(approveReq.request.body).toEqual({
      reason: 'Compliance re-approved merchant application after previous rejection.'
    });
  });

  it('labels start review as re-open for a rejected merchant', () => {
    initWithDocuments([], { ...mockProfile, status: MerchantStatus.Rejected });

    component.requestAction('start-review');
    expect(component.confirmAction()?.title).toBe('Re-open Review');
  });

  it('openActionsTab switches to the Actions tab', () => {
    initWithDocuments([]);

    component.openActionsTab();
    expect(component.activeTab()).toBe('actions');
  });

  it('Transactions tab lists this merchant\'s transactions from Payment admin/transactions', () => {
    initProfile();

    component.setTab('transactions');
    const req = httpMock.expectOne(r => r.url.endsWith('api/v1/admin/transactions'));
    expect(req.request.method).toBe('GET');
    expect(req.request.params.get('merchantId')).toBe('m-123');
    expect(req.request.params.get('pageNumber')).toBe('1');
    expect(req.request.params.get('sortDirection')).toBe('desc');
    req.flush({
      success: true,
      data: {
        page: 1, pageSize: 10, totalCount: 1, totalPages: 1,
        items: [{ id: 'tx-1', merchantId: 'm-123', type: 'charge', status: 'succeeded', amount: 150, currency: 'ETB' }]
      }
    });

    expect(component.txPage()?.items.length).toBe(1);
    expect(component.fmtMoney(150, 'ETB')).toBe('ETB 150.00');
  });

  it('Transactions status filter reloads from page 1 with the status', () => {
    initProfile();
    component.setTab('transactions');
    httpMock.expectOne(r => r.url.endsWith('api/v1/admin/transactions'))
      .flush({ success: true, data: { page: 1, pageSize: 10, totalCount: 0, totalPages: 1, items: [] } });

    component.setTxStatus('failed');
    const req = httpMock.expectOne(r => r.url.endsWith('api/v1/admin/transactions'));
    expect(req.request.params.get('status')).toBe('failed');
    expect(req.request.params.get('pageNumber')).toBe('1');
    req.flush({ success: true, data: { page: 1, pageSize: 10, totalCount: 0, totalPages: 1, items: [] } });
  });

  it('opening a transaction navigates to /transactions filtered to the merchant', () => {
    initProfile();
    const navigateSpy = spyOn(router, 'navigate');

    component.openTransaction({ id: 'tx-9' } as never);
    expect(navigateSpy).toHaveBeenCalledWith(['/transactions'], {
      queryParams: { merchantId: 'm-123', transaction: 'tx-9' }
    });

    component.openTransaction();
    expect(navigateSpy).toHaveBeenCalledWith(['/transactions'], { queryParams: { merchantId: 'm-123' } });
  });

  it('Integration tab loads provider integrations from Payment admin/merchant-integrations', () => {
    initProfile();

    component.setTab('integration');
    const req = httpMock.expectOne(r => r.url.endsWith('api/v1/admin/merchant-integrations'));
    expect(req.request.params.get('merchantId')).toBe('m-123');
    req.flush({
      success: true,
      data: [{ id: 'mi-1', merchantId: 'm-123', name: 'Telebirr', environment: 'Live', status: 'Active', paymentMethods: 'wallet, card' }]
    });

    httpMock.expectNone(r => r.url.includes('/integration') && !r.url.includes('merchant-integrations'));
    expect(component.providerIntegrations().length).toBe(1);
    expect(component.paymentMethodList('wallet, card')).toEqual(['wallet', 'card']);
  });

  it('History tab loads Admin audit entries for the merchant', () => {
    initProfile();

    component.setTab('history');
    const req = httpMock.expectOne(r => r.url.endsWith('api/v1/admin/audit'));
    expect(req.request.params.get('merchantId')).toBe('m-123');
    req.flush({
      success: true,
      data: {
        page: 1, pageSize: 50, totalCount: 1, totalPages: 1,
        items: [{ id: 'a-1', action: 'approval.decided', actorName: 'Hana', actorType: 'staff', sourceModule: 'admin', outcome: 'Success', occurredAtUtc: '2026-11-20T10:00:00Z' }]
      }
    });

    expect(component.auditHistory().length).toBe(1);
    expect(component.auditActor(component.auditHistory()[0])).toBe('Hana');
  });
});
