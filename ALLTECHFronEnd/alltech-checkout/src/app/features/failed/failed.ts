import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, Router } from '@angular/router';
import { CheckoutService } from '../../core/services/checkout.service';
import { PaymentIntent } from '../../shared/models/checkout.models';

@Component({
  selector: 'app-failed',
  standalone: true,
  imports: [CommonModule],
  template: `
    <main class="receipt-page">
      <article class="receipt">
        <header class="receipt-head">
          <span class="badge badge-failed">Not paid</span>
          <h1 class="receipt-title">Payment unsuccessful</h1>
          <p class="receipt-amount" *ngIf="intent">{{ formattedAmount }}</p>
        </header>

        <dl class="receipt-rows" *ngIf="intent">
          <div class="row"><dt>Order reference</dt><dd class="mono">{{ intent.orderReference }}</dd></div>
          <div class="row"><dt>Status</dt><dd class="status-text status-failed">Failed</dd></div>
        </dl>

        <footer class="receipt-foot">
          <button type="button" class="btn btn-primary" (click)="retryPayment()">Try again</button>
        </footer>
      </article>
    </main>
  `,
  styles: [`
    :host { display: block; }
    .receipt-page {
      min-height: 100vh; display: flex; align-items: center; justify-content: center;
      padding: 24px 16px; background: #F4F6F8; font-family: Inter, system-ui, sans-serif; color: #111827;
    }
    .receipt {
      width: 100%; max-width: 440px; background: #FFFFFF; border: 1px solid #E5E7EB;
      border-radius: 12px; padding: 32px 28px; box-shadow: 0 1px 2px rgba(16, 24, 40, 0.06);
    }
    .receipt-head { text-align: center; padding-bottom: 24px; border-bottom: 1px solid #EEF0F3; }
    .badge {
      display: inline-block; font-size: 12px; font-weight: 600; letter-spacing: 0.04em;
      text-transform: uppercase; padding: 4px 10px; border-radius: 999px;
    }
    .badge-failed { background: #FDECEC; color: #B42318; }
    .receipt-title { margin: 14px 0 6px; font-size: 16px; font-weight: 600; color: #374151; }
    .receipt-amount { margin: 0; font-size: 32px; font-weight: 700; letter-spacing: -0.01em; }
    .receipt-rows { margin: 0; padding: 8px 0; }
    .row {
      display: flex; justify-content: space-between; gap: 16px; padding: 12px 0;
      border-bottom: 1px solid #F1F3F5; font-size: 14px;
    }
    .row:last-child { border-bottom: none; }
    dt { color: #6B7280; }
    dd { margin: 0; text-align: right; font-weight: 500; word-break: break-all; }
    .mono { font-family: ui-monospace, SFMono-Regular, Menlo, monospace; font-size: 13px; }
    .status-failed { color: #B42318; }
    .receipt-foot { margin-top: 24px; }
    .btn {
      width: 100%; font: inherit; font-size: 15px; font-weight: 600; padding: 12px 18px;
      border-radius: 8px; cursor: pointer; border: 1px solid transparent;
    }
    .btn-primary { background: #111827; color: #FFFFFF; }
    .btn-primary:hover { background: #1F2937; }
  `]
})
export class Failed implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly checkoutService = inject(CheckoutService);

  intentId = '';
  intent: PaymentIntent | null = null;

  ngOnInit(): void {
    this.intentId = this.route.snapshot.paramMap.get('id') || '';
    if (this.intentId) {
      // Best-effort: the receipt context is helpful but the failure page must
      // render even if the intent can no longer be loaded.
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

  retryPayment(): void {
    if (this.intentId) {
      this.router.navigate(['/checkout', this.intentId]);
    } else {
      this.router.navigate(['/']);
    }
  }
}
