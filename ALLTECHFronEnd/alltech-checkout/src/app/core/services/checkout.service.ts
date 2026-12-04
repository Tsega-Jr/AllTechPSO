import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, map, timer, switchMap, takeWhile } from 'rxjs';
import { ApiResponse, PaymentIntent, ProcessPaymentRequest, ProcessPaymentResult } from '../../shared/models/checkout.models';
import { isTerminalStatus } from '../../shared/outcome';

@Injectable({
  providedIn: 'root'
})
export class CheckoutService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/api/v1/payments/intents';

  getIntent(id: string): Observable<PaymentIntent> {
    return this.http.get<ApiResponse<PaymentIntent>>(`${this.baseUrl}/${id}`).pipe(
      map(res => res.data)
    );
  }

  pay(id: string, payload: ProcessPaymentRequest): Observable<ProcessPaymentResult> {
    return this.http.post<ApiResponse<ProcessPaymentResult>>(`${this.baseUrl}/${id}/pay`, payload).pipe(
      map(res => res.data)
    );
  }

  /** Sandbox-only: completes a test intent as succeeded. The server refuses live intents. */
  simulateSuccess(id: string): Observable<PaymentIntent> {
    return this.http.post<ApiResponse<PaymentIntent>>(`${this.baseUrl}/${id}/simulate-success`, {}).pipe(
      map(res => res.data)
    );
  }

  /**
   * Polls the intent until a terminal status, emitting every observed status.
   * Wallet and bank rails are asynchronous (Telebirr USSD push, bank
   * confirmation), so the UI follows the real status instead of guessing.
   * Completes on its own once a terminal status arrives (inclusive emit).
   */
  watchIntent(id: string, intervalMs = 2500): Observable<PaymentIntent> {
    return timer(0, intervalMs).pipe(
      switchMap(() => this.getIntent(id)),
      takeWhile(intent => !isTerminalStatus(intent.status), true)
    );
  }
}
