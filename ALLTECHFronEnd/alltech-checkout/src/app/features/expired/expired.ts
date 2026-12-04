import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, Router } from '@angular/router';
import { CheckoutService } from '../../core/services/checkout.service';
import { PaymentIntent } from '../../shared/models/checkout.models';

/**
 * Expired outcome page — the payment window closed before the provider
 * confirmed (customer never completed the wallet push / bank confirmation).
 * Errors while loading the intent are intentionally non-fatal: the page is
 * informative and must still offer the retry path.
 */
@Component({
  selector: 'app-expired',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div class="checkout-container">
      <div class="checkout-card">
        <div class="expired-header">
          <div class="expired-icon">&#9201;</div>
          <h1>Payment Expired</h1>
          <p>The payment window closed before the payment was confirmed. No funds were debited.</p>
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
          </div>

          <button class="btn-primary" (click)="retry()">Try Again</button>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .expired-header {
      background: linear-gradient(135deg, #b45309 0%, #f59e0b 100%);
      color: #fff;
      padding: 32px 24px;
      text-align: center;

      .expired-icon { font-size: 40px; margin-bottom: 12px; }
      h1 { font-size: 1.4rem; margin-bottom: 6px; }
      p { font-size: 0.88rem; opacity: 0.95; }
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
        .bold { font-weight: 700; color: #b45309; }
      }
    }

    .btn-primary {
      width: 100%;
      padding: 12px;
      border: none;
      border-radius: 10px;
      background: #0f172a;
      color: #fff;
      font-weight: 600;
      cursor: pointer;

      &:hover { background: #1e293b; }
    }
  `]
})
export class Expired implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly checkoutService = inject(CheckoutService);

  intent: PaymentIntent | null = null;
  private intentId = '';

  ngOnInit(): void {
    this.intentId = this.route.snapshot.paramMap.get('id') || '';
    if (this.intentId) {
      this.checkoutService.getIntent(this.intentId).subscribe({
        next: (res) => (this.intent = res),
        error: () => {},
      });
    }
  }

  get formattedAmount(): string {
    if (!this.intent) return '0.00 ETB';
    const amount = (this.intent.amountMinorUnits || 0) / 100.0;
    return `${amount.toLocaleString('en-US', { minimumFractionDigits: 2 })} ${this.intent.currency || 'ETB'}`;
  }

  retry(): void {
    this.router.navigate(['/checkout', this.intentId || 'demo']);
  }
}
