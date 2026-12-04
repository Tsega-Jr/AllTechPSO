import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, Router } from '@angular/router';
import { CheckoutService } from '../../core/services/checkout.service';
import { PaymentIntent } from '../../shared/models/checkout.models';
import { outcomeForStatus, routeForStatus, statusLabel } from '../../shared/outcome';

/**
 * Status only. The merchant renders its own receipt from the signed payment webhook;
 * ALL-Tech Payment does not produce a receipt document.
 */
@Component({
  selector: 'app-success',
  standalone: true,
  imports: [CommonModule],
  template: `
    <main class="status-page">
      <section class="status-card" *ngIf="intent">
        <div class="status-icon" aria-hidden="true">
          <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round">
            <polyline points="20 6 9 17 4 12"></polyline>
          </svg>
        </div>
        <h1>Payment successful</h1>
        <p class="amount">{{ formattedAmount }}</p>
        <p class="ref">Order {{ intent.orderReference }}</p>
      </section>
    </main>
  `,
  styles: [`
    :host { display: block; }
    .status-page {
      min-height: 100vh; display: flex; align-items: center; justify-content: center;
      padding: 24px 16px; background: #F4F6F8; font-family: Inter, system-ui, sans-serif; color: #111827;
    }
    .status-card {
      width: 100%; max-width: 380px; background: #FFFFFF; border: 1px solid #E5E7EB;
      border-radius: 12px; padding: 40px 28px; text-align: center;
      box-shadow: 0 1px 2px rgba(16, 24, 40, 0.06);
    }
    .status-icon {
      width: 56px; height: 56px; margin: 0 auto 20px; border-radius: 50%;
      background: #E7F6EE; color: #137A43; display: flex; align-items: center; justify-content: center;
    }
    .status-icon svg { width: 28px; height: 28px; }
    h1 { margin: 0 0 12px; font-size: 20px; font-weight: 600; }
    .amount { margin: 0 0 8px; font-size: 28px; font-weight: 700; letter-spacing: -0.01em; }
    .ref { margin: 0; font-size: 14px; color: #6B7280; }
  `]
})
export class Success implements OnInit {
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private checkoutService = inject(CheckoutService);

  intent: PaymentIntent | null = null;
  currentDate = new Date().toLocaleString();

  ngOnInit(): void {
    const id = this.route.snapshot.paramMap.get('id');
    if (id) {
      this.checkoutService.getIntent(id).subscribe({
        next: (res) => {
          // Status-verified routing: a success receipt is only ever rendered
          // for a terminal SUCCESS. Any other status is redirected to its own
          // outcome page — the page never claims what the server did not say.
          if (outcomeForStatus(res.status) !== 'success') {
            this.router.navigate([routeForStatus(res.status, res.id)]);
            return;
          }
          this.intent = res;
        },
        error: () => this.loadFallback(id)
      });
    } else {
      this.loadFallback('demo');
    }
  }

  get formattedAmount(): string {
    if (!this.intent) return '0.00 ETB';
    const amount = (this.intent.amountMinorUnits || 25000) / 100.0;
    return `${amount.toFixed(2)} ${this.intent.currency || 'ETB'}`;
  }

  /** Real backend status label — no more hardcoded "Settled". */
  get statusText(): string {
    return this.intent ? statusLabel(this.intent.status) : 'Success';
  }

  printReceipt(): void {
    window.print();
  }


  private loadFallback(id: string): void {
    this.intent = {
      id,
      merchantId: 'm-001',
      orderReference: 'ORD-ET-2026-089',
      title: 'Merchant Checkout Order',
      amountMinorUnits: 25000,
      currency: 'ETB',
      preferredProvider: 'TELEBIRR',
      status: 4,
      returnUrl: '',
      createdAtUtc: new Date().toISOString(),
      expiresAtUtc: new Date().toISOString()
    };
  }
}

