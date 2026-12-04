import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, Router } from '@angular/router';

@Component({
  selector: 'app-qr',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div class="checkout-container">
      <div class="checkout-card">
        <div class="checkout-header">
          <h1>Scan to Pay</h1>
          <p>Open your mobile banking or Telebirr app</p>
        </div>

        <div class="checkout-body text-center">
          <div class="qr-wrapper">
            <svg class="qr-code" viewBox="0 0 100 100" width="180" height="180">
              <!-- Stylized procedural QR pattern -->
              <rect width="100" height="100" fill="#fff"/>
              <rect x="10" y="10" width="25" height="25" fill="#082054"/>
              <rect x="15" y="15" width="15" height="15" fill="#fff"/>
              <rect x="18" y="18" width="9" height="9" fill="#082054"/>
              <rect x="65" y="10" width="25" height="25" fill="#082054"/>
              <rect x="70" y="15" width="15" height="15" fill="#fff"/>
              <rect x="73" y="18" width="9" height="9" fill="#082054"/>
              <rect x="10" y="65" width="25" height="25" fill="#082054"/>
              <rect x="15" y="70" width="15" height="15" fill="#fff"/>
              <rect x="18" y="73" width="9" height="9" fill="#082054"/>
              <rect x="42" y="15" width="12" height="6" fill="#082054"/>
              <rect x="45" y="25" width="6" height="12" fill="#082054"/>
              <rect x="40" y="45" width="20" height="20" fill="#082054"/>
              <rect x="45" y="50" width="10" height="10" fill="#009FB5"/>
              <rect x="68" y="48" width="16" height="8" fill="#082054"/>
              <rect x="20" y="48" width="14" height="8" fill="#082054"/>
              <rect x="65" y="68" width="18" height="18" fill="#082054"/>
            </svg>
          </div>

          <div class="qr-instructions">
            <ol>
              <li>Open Telebirr, CBE Birr, or Bank app on your phone.</li>
              <li>Tap <strong>Scan QR</strong> and point camera at screen.</li>
              <li>Confirm amount and enter your PIN.</li>
            </ol>
          </div>

          <button class="btn-primary" (click)="completePayment()">
            I Have Paid
          </button>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .text-center { text-align: center; }
    .qr-wrapper {
      padding: 20px;
      background: #f8fafc;
      border: 1px solid #e2e8f0;
      border-radius: 14px;
      display: inline-block;
      margin: 16px auto 20px;
    }
    .qr-code { display: block; border-radius: 8px; }
    .qr-instructions {
      text-align: left;
      background: #f1f7fc;
      padding: 14px 18px;
      border-radius: 10px;
      font-size: 0.85rem;
      color: #334155;
      margin-bottom: 24px;

      ol { margin-left: 18px; line-height: 1.6; }
    }
  `]
})
export class Qr implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  intentId = '';

  ngOnInit(): void {
    this.intentId = this.route.snapshot.paramMap.get('id') || '';
  }

  completePayment(): void {
    this.router.navigate(['/success', this.intentId]);
  }
}
