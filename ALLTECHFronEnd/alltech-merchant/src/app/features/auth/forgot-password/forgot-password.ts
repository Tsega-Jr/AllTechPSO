import { Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';

import { ApiService } from '../../../core/services/api.service';

@Component({
  selector: 'app-forgot-password',
  imports: [FormsModule, RouterLink],
  templateUrl: './forgot-password.html',
  styles: []
})
export class ForgotPassword {
  private readonly api = inject(ApiService);

  protected phone = '';
  protected busy = false;
  protected sent = false;
  protected error: string | null = null;

  onSubmit(): void {
    if (this.busy) {
      return;
    }

    const trimmed = this.phone.trim();
    if (!trimmed) {
      this.error = 'Phone number is required.';
      return;
    }

    // '+' is only allowed before phone digits; valid phone format check
    const phonePattern = /^\+?[0-9\s\-()]{7,18}$/;
    if (!phonePattern.test(trimmed)) {
      this.error = 'Please enter a valid phone number (e.g. +251 9XX XXX XXXX).';
      return;
    }

    this.busy = true;
    this.error = null;

    const payload = {
      phone: trimmed,
      requiredType: 'Merchant',
      clientBaseUrl: typeof window !== 'undefined' ? window.location.origin : undefined
    };

    this.api.post<{ message: string }>('auth/forgot-password', payload).subscribe({
      next: () => {
        this.busy = false;
        this.sent = true;
      },
      error: (err) => {
        this.busy = false;
        this.error = ApiService.errorMessage(err);
      }
    });
  }
}