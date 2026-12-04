import { Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';

import { ApiService } from '../../../core/services/api.service';
import { AuthService } from '../../../core/services/auth.service';

@Component({
  selector: 'app-login',
  imports: [FormsModule, RouterLink],
  templateUrl: './login.html',
  styleUrl: './login.scss'
})
export class Login {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  protected phone = '';
  protected password = '';
  protected busy = false;
  protected error: string | null = null;
  protected showPassword = false;
  protected readonly notice: string | null = this.readNotice();

  toggleShowPassword(): void {
    this.showPassword = !this.showPassword;
  }

  private readNotice(): string | null {
    const query = this.route.snapshot.queryParamMap;
    if (query.get('unauthorized')) {
      return 'Access denied. Only merchant accounts can log in to the merchant portal.';
    }
    if (query.get('expired')) {
      return 'Your session expired. Please log in again.';
    }
    if (query.get('reset')) {
      return 'Your password has been updated. Please log in.';
    }
    if (query.get('registered')) {
      return 'Application submitted! Please log in to complete your document verification and onboarding.';
    }
    return null;
  }

  onSubmit(): void {
    if (this.busy) {
      return;
    }

    const trimmedPhone = this.phone.trim();
    if (!trimmedPhone) {
      this.error = 'Phone number is required.';
      return;
    }

    // '+' is only allowed before the phone digits; other characters other than digits/formatting are invalid
    const phonePattern = /^\+?[0-9\s\-]+$/;
    if (!phonePattern.test(trimmedPhone)) {
      this.error = 'Invalid phone number or password.';
      return;
    }

    this.busy = true;
    this.error = null;

    this.auth.login(trimmedPhone, this.password).subscribe({
      next: () => {
        // Only if a merchant is not done with KYC and merchant role is merchant owner redirect to account
        const isMerchantOwner = this.auth.isMerchantOwner();

        if (!isMerchantOwner) {
          this.busy = false;
          void this.router.navigate(['/dashboard']);
          return;
        }

        // Merchant owner: check KYC onboarding and verification status.
        // AuthService.login() already loaded the merchant profile, so reuse it
        // instead of issuing another GET /merchants/me on the login path.
        this.busy = false;
        if (this.auth.isDemo()) {
          void this.router.navigate(['/dashboard']);
          return;
        }
        const merchant = this.auth.currentMerchant();
        if (!merchant) {
          // Profile could not be loaded; don't strand the user in onboarding.
          void this.router.navigate(['/dashboard']);
          return;
        }
        const isKycDone = merchant?.status === 'Active' || merchant?.status === 'Approved';

        if (!isKycDone) {
          const targetTab = !merchant?.tin ? 'business' : 'kyc';
          void this.router.navigate(['/account'], {
            queryParams: { tab: targetTab, onboarding: '1' }
          });
        } else {
          void this.router.navigate(['/dashboard']);
        }
      },
      error: (error) => {
        this.busy = false;
        const msg = ApiService.errorMessage(error);
        if (msg && !msg.toLowerCase().includes('superseded')) {
          this.error = msg;
        } else {
          this.error = null;
        }
      }
    });
  }
}