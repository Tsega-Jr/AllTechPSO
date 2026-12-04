import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting, HttpTestingController } from '@angular/common/http/testing';
import { provideRouter, Router } from '@angular/router';
import { Merchants } from './merchants';
import { MerchantStateService } from './merchant-state.service';
import { AdminMerchantListItemDto, MerchantStatus, MerchantRiskTier, MerchantKybState, LegalEntityType } from '../../shared/models/admin';

describe('Merchants Component', () => {
  let fixture: ComponentFixture<Merchants>;
  let component: Merchants;
  let httpMock: HttpTestingController;
  let router: Router;
  let stateService: MerchantStateService;

  const mockMerchants: AdminMerchantListItemDto[] = [
    {
      id: 'm-123',
      name: 'Acme Trade PLC',
      legalName: 'Acme Trade Private Limited Company',
      tradingName: 'Acme Store',
      tin: '0012345678',
      supportPhone: '+251911223344',
      supportEmail: 'support@acme.et',
      status: MerchantStatus.Active,
      riskTier: MerchantRiskTier.Low,
      kybState: MerchantKybState.Verified,
      legalEntityType: LegalEntityType.PrivateLimitedCompany,
      registrationNumber: 'REG-998877',
      businessSector: 'Retail',
      createdAtUtc: '2026-01-10T10:00:00Z',
      updatedAtUtc: null
    }
  ];

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [Merchants],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([])
      ]
    }).compileComponents();

    httpMock = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
    stateService = TestBed.inject(MerchantStateService);
    stateService.reset();

    fixture = TestBed.createComponent(Merchants);
    component = fixture.componentInstance;
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('should initialize and load merchants list', () => {
    fixture.detectChanges();

    const req = httpMock.expectOne(r => r.url.includes('api/v1/admin/merchants'));
    expect(req.request.method).toBe('GET');
    req.flush({
      success: true,
      data: {
        items: mockMerchants,
        page: 1,
        pageSize: 20,
        totalCount: 1,
        totalPages: 1
      }
    });

    expect(component.merchants()?.items.length).toBe(1);
    expect(component.merchants()?.items[0].name).toBe('Acme Trade PLC');
  });

  it('openDetail should navigate to /merchants/:id instead of opening a drawer', () => {
    const navigateSpy = spyOn(router, 'navigate');
    component.openDetail(mockMerchants[0]);

    expect(navigateSpy).toHaveBeenCalledWith(['/merchants', 'm-123']);
  });

  it('should preserve search and filter state in MerchantStateService', () => {
    fixture.detectChanges();
    const req = httpMock.expectOne(r => r.url.includes('api/v1/admin/merchants'));
    req.flush({
      success: true,
      data: { items: [], page: 1, pageSize: 20, totalCount: 0, totalPages: 1 }
    });

    component.search.set('Acme');
    component.statusFilter.set('Active');
    component.riskFilter.set('Low');
    component.kybFilter.set('Verified');
    component.onSearch();

    const searchReq = httpMock.expectOne(r => r.url.includes('api/v1/admin/merchants'));
    searchReq.flush({
      success: true,
      data: { items: mockMerchants, page: 1, pageSize: 20, totalCount: 1, totalPages: 1 }
    });

    expect(stateService.search()).toBe('Acme');
    expect(stateService.statusFilter()).toBe('Active');
    expect(stateService.riskFilter()).toBe('Low');
    expect(stateService.kybFilter()).toBe('Verified');
  });
});
