import { Component, OnInit, OnDestroy, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, Router } from '@angular/router';
import { Subscription, interval } from 'rxjs';
import { CheckoutService } from '../../core/services/checkout.service';
import { PaymentIntent } from '../../shared/models/checkout.models';
import { isTerminalStatus, isLocallyExpired, remainingLabel, routeForStatus, statusLabel } from '../../shared/outcome';

/**
 * Pending outcome page — the page wallet/bank payments live on while the
 * provider is still confirming (Telebirr USSD push, bank callbacks).
 * It polls the server-verified status and never guesses an outcome:
 * a redirect to success is only ever made by a terminal SUCCESS status.
 */
@Component({
  selector: 'app-pending',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div class="checkout-container">
      <div class="checkout-card">
        <div class="pending-header">
          <div class="spinner" aria-hidden="true"></div>
          <h1>Waiting for Confirmation</h1>
          <p>Complete the payment on your phone. This page updates automatically.</p>
        </div>

        <div class="checkout-body">
          <div class="receipt-box" *ngIf="intent">
            <div class="row">
              <span class="label">Order Reference</span>
              <span class="val mono">{{ intent.orderReference }}</span>
            </div>
            <div class="row">
              <span class="label">Amount</span>
              <span class="val bold">{{ formattedAmount }}</span>
            </div>
            <div class="row">
              <span class="label">Status</span>
              <span class="val status-pill">{{ statusText }}</span>
            </div>
            <div class="row" *ngIf="countdown">
              <span class="label">Expires in</span>
              <span class="val bold mono">{{ countdown }}</span>
            </div>
          </div>

          <p class="hint" *ngIf="pollFailed">
            We lost contact with the payment service. <a (click)="reload()">Reload this page</a> to try again.
          </p>

          <button *ngIf="intent?.isSandbox" class="btn-secondary sandbox-simulate-btn" (click)="simulateApproval()">
            Simulate approval (sandbox)
          </button>
          <button class="btn-secondary" (click)="backToCheckout()">Back to Checkout</button>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .pending-header {
      background: linear-gradient(135deg, #1d4ed8 0%, #3b82f6 100%);
      color: #fff;
      padding: 32px 24px;
      text-align: center;

      h1 { font-size: 1.4rem; margin-bottom: 6px; }
      p { font-size: 0.88rem; opacity: 0.9; }

      .spinner {
        width: 44px;
        height: 44px;
        margin: 0 auto 16px;
        border: 4px solid rgba(255, 255, 255, 0.3);
        border-top-color: #fff;
        border-radius: 50%;
        animation: spin 1s linear infinite;
      }

      @keyframes spin { to { transform: rotate(360deg); } }
    }

    .checkout-body { padding: 24px; }

    .receipt-box {
      background: #f8fafc;
      border: 1px solid #e2e8f0;
      border-radius: 12px;
      padding: 16px;
      margin-bottom: 24px;

      .row {
        display: flex;
        justify-content: space-between;
        padding: 8px 0;
        font-size: 0.88rem;
        border-bottom: 1px dashed #e2e8f0;

        &:last-child { border-bottom: none; }
        .label { color: #64748b; }
        .val { color: #0f172a; }
        .bold { font-weight: 700; color: #1d4ed8; }
        .status-pill {
          background: #dbeafe;
          color: #1e40af;
          padding: 2px 8px;
          border-radius: 999px;
          font-size: 0.75rem;
          font-weight: 700;
        }
      }
    }

    .hint {
      font-size: 0.85rem;
      color: #92400e;
      background: #fffbeb;
      border: 1px solid #fde68a;
      border-radius: 10px;
      padding: 12px;
      margin-bottom: 16px;

      a { color: #1d4ed8; cursor: pointer; text-decoration: underline; }
    }

    .btn-secondary {
      width: 100%;
      padding: 12px;
      border: 1px solid #cbd5e1;
      border-radius: 10px;
      background: #fff;
      color: #334155;
      font-weight: 600;
      cursor: pointer;

      &:hover { background: #f8fafc; }
    }
  `]
})
export class Pending implements OnInit, OnDestroy {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly checkoutService = inject(CheckoutService);

  intent: PaymentIntent | null = null;
  countdown = '';
  pollFailed = false;
  private intentId = '';
  private pollSub?: Subscription;
  private tickSub?: Subscription;

  ngOnInit(): void {
    this.intentId = this.route.snapshot.paramMap.get('id') || '';
    if (!this.intentId) {
      this.router.navigate(['/']);
      return;
    }

    this.pollSub = this.checkoutService.watchIntent(this.intentId).subscribe({
      next: (intent) => this.onStatus(intent),
      error: () => (this.pollFailed = true),
    });

    this.tickSub = interval(1000).subscribe(() => this.tick());
  }

  get statusText(): string {
    return this.intent ? statusLabel(this.intent.status) : 'Pending';
  }

  get formattedAmount(): string {
    if (!this.intent) return '0.00 ETB';
    const amount = (this.intent.amountMinorUnits || 0) / 100.0;
    return `${amount.toLocaleString('en-US', { minimumFractionDigits: 2 })} ${this.intent.currency || 'ETB'}`;
  }

  private onStatus(intent: PaymentIntent): void {
    this.pollFailed = false;
    this.intent = intent;
    this.tick();

    if (isTerminalStatus(intent.status)) {
      this.stop();
      this.router.navigate([routeForStatus(intent.status, this.intentId)]);
    }
  }

  private tick(): void {
    if (!this.intent) return;

    if (isLocallyExpired(this.intent)) {
      this.stop();
      this.router.navigate(['/expired', this.intentId]);
      return;
    }

    this.countdown = remainingLabel(this.intent.expiresAtUtc);
  }

  backToCheckout(): void {
    this.router.navigate(['/checkout', this.intentId]);
  }

  /** Sandbox-only: completes a test intent; the poll then routes to the success page. */
  simulateApproval(): void {
    if (!this.intent?.isSandbox) return;
    this.checkoutService.simulateSuccess(this.intentId).subscribe({
      error: () => (this.pollFailed = true),
    });
  }

  reload(): void {
    window.location.reload();
  }

  private stop(): void {
    this.pollSub?.unsubscribe();
    this.tickSub?.unsubscribe();
  }

  ngOnDestroy(): void {
    this.stop();
  }
}
