import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { fakeAsync, tick } from '@angular/core/testing';
import { CheckoutService } from './checkout.service';
import { ApiResponse, PaymentIntent } from '../../shared/models/checkout.models';

const intent = (status: number): PaymentIntent => ({
  id: 'p1',
  merchantId: 'm-001',
  orderReference: 'ORD-ET-2026-089',
  title: 'Demo Merchant',
  amountMinorUnits: 25000,
  currency: 'ETB',
  preferredProvider: 'TELEBIRR',
  status,
  returnUrl: '',
  createdAtUtc: '2026-10-17T00:00:00.000Z',
  expiresAtUtc: '2026-10-17T00:30:00.000Z',
});

const envelope = <T>(data: T): ApiResponse<T> => ({ success: true, data });

describe('CheckoutService', () => {
  let service: CheckoutService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [CheckoutService, provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(CheckoutService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('unwraps the ApiResponse envelope on getIntent', () => {
    let received: PaymentIntent | null = null;
    service.getIntent('p1').subscribe((r) => (received = r));

    http.expectOne('/api/v1/payments/intents/p1').flush(envelope(intent(2)));
    expect(received!.status).toBe(2);
    expect(received!.orderReference).toBe('ORD-ET-2026-089');
  });

  it('watchIntent polls until a terminal status, then completes', fakeAsync(() => {
    const seen: (number | string)[] = [];
    let completed = false;

    service.watchIntent('p1', 1000).subscribe({
      next: (r) => seen.push(r.status),
      complete: () => (completed = true),
    });

    // First tick: still pending — keep polling.
    http.expectOne('/api/v1/payments/intents/p1').flush(envelope(intent(2)));
    expect(seen).toEqual([2]);
    expect(completed).toBeFalse();

    // Second tick after the interval: terminal success — emit and complete.
    tick(1000);
    http.expectOne('/api/v1/payments/intents/p1').flush(envelope(intent(4)));
    expect(seen).toEqual([2, 4]);
    expect(completed).toBeTrue();

    // No further requests after completion.
    tick(5000);
    http.expectNone('/api/v1/payments/intents/p1');
  }));
});
