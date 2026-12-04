import { ComponentFixture, TestBed, fakeAsync, tick } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting, HttpTestingController } from '@angular/common/http/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { Transactions } from './transactions';

describe('Transactions deep link', () => {
  let fixture: ComponentFixture<Transactions>;
  let component: Transactions;
  let httpMock: HttpTestingController;

  const emptyPage = { page: 1, pageSize: 10, totalCount: 0, totalPages: 1, items: [] };
  const tx = { id: 'tx-9', merchantId: 'm-1', type: 'charge', status: 'succeeded', amount: 10, currency: 'ETB' };

  function setup(query: Record<string, string>): void {
    TestBed.configureTestingModule({
      imports: [Transactions],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: convertToParamMap(query) } } }
      ]
    });
    httpMock = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(Transactions);
    component = fixture.componentInstance;
  }

  function flushMerchantLookup(): void {
    tick(250);
    httpMock.expectOne(r => r.url.endsWith('api/v1/admin/merchants') && r.params.get('pageSize') === '20')
      .flush({ success: true, data: emptyPage });
  }

  afterEach(() => httpMock.verify());

  it('pre-selects the merchant from ?merchantId= and filters the list by it', fakeAsync(() => {
    setup({ merchantId: 'm-1' });
    component.ngOnInit();

    httpMock.expectOne(r => r.url.endsWith('api/v1/admin/merchants/m-1'))
      .flush({ success: true, data: { id: 'm-1', legalName: 'Acme PLC', name: 'Acme' } });
    const list = httpMock.expectOne(r => r.url.endsWith('api/v1/admin/transactions'));
    expect(list.request.params.get('merchantId')).toBe('m-1');
    list.flush({ success: true, data: emptyPage });
    flushMerchantLookup();

    expect(component.merchantId()).toBe('m-1');
    expect(component.merchantSearch()).toBe('Acme PLC');
  }));

  it('opens the detail drawer for ?transaction=', fakeAsync(() => {
    setup({ transaction: 'tx-9' });
    component.ngOnInit();

    // Deep-link lookup, then the regular detail + refunds loads from openDetail().
    const detailReqs = httpMock.match(r => r.url.endsWith('api/v1/admin/transactions/tx-9'));
    expect(detailReqs.length).toBe(1);
    detailReqs[0].flush({ success: true, data: { transaction: tx, attempts: [], ledgerEntries: [], timeline: [] } });

    httpMock.expectOne(r => r.url.endsWith('api/v1/admin/transactions/tx-9'))
      .flush({ success: true, data: { transaction: tx, attempts: [], ledgerEntries: [], timeline: [] } });
    httpMock.expectOne(r => r.url.endsWith('api/v1/admin/transactions/tx-9/refunds'))
      .flush({ success: true, data: [] });
    httpMock.expectOne(r => r.url.endsWith('api/v1/admin/transactions'))
      .flush({ success: true, data: emptyPage });
    flushMerchantLookup();

    expect(component.selectedTransaction()?.id).toBe('tx-9');
    expect(component.detail()?.transaction.id).toBe('tx-9');
  }));
});
