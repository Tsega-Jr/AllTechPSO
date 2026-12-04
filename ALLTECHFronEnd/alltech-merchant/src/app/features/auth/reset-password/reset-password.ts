import { Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';

import { ApiService } from '../../../core/services/api.service';

@Component({
  selector: 'app-reset-password',
  imports: [FormsModule, RouterLink],
  templateUrl: './reset-password.html',
  styleUrl: './reset-password.scss'
})
export class ResetPassword {
  private readonly api = inject(ApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected readonly phone = this.route.snapshot.queryParamMap.get('phone') ?? '';
  protected readonly token = this.route.snapshot.queryParamMap.get('token') ?? '';
  
  protected password = '';
  protected confirmPassword = '';
  protected showPassword = false;
  protected showConfirmPassword = false;
  
  protected busy = false;
  protected done = false;
  protected error: string | null = null;
  protected tokenExpired = false;

  get invalidLink(): boolean {
    return !this.phone.trim() || !this.token.trim() || this.tokenExpired;
  }

  get hasMinLength(): boolean {
    return this.password.length >= 10;
  }

  get hasUpper(): boolean {
    return /[A-Z]/.test(this.password);
  }

  get hasLower(): boolean {
    return /[a-z]/.test(this.password);
  }

  get hasDigit(): boolean {
    return /[0-9]/.test(this.password);
  }

  get hasSymbol(): boolean {
    return /[^A-Za-z0-9]/.test(this.password);
  }

  get isPasswordValid(): boolean {
    return this.hasMinLength && this.hasUpper && this.hasLower && this.hasDigit && this.hasSymbol;
  }

  get passwordsMatch(): boolean {
    return this.password.length > 0 && this.confirmPassword.length > 0 && this.password === this.confirmPassword;
  }

  get passwordMismatch(): boolean {
    return this.confirmPassword.length > 0 && this.password !== this.confirmPassword;
  }

  toggleShowPassword(): void {
    this.showPassword = !this.showPassword;
  }

  toggleShowConfirmPassword(): void {
    this.showConfirmPassword = !this.showConfirmPassword;
  }

  onSubmit(): void {
    if (this.busy || this.invalidLink) {
      return;
    }

    if (!this.password) {
      this.error = 'Please enter a new password.';
      return;
    }

    if (!this.isPasswordValid) {
      this.error = 'Password must meet all security requirements (min 10 chars, uppercase, lowercase, number, symbol).';
      return;
    }

    if (this.password !== this.confirmPassword) {
      this.error = 'Passwords do not match. Please ensure both fields are identical.';
      return;
    }

    this.busy = true;
    this.error = null;

    this.api.post<{ message: string }>('auth/reset-password', {
      phone: this.phone.trim(),
      token: this.token.trim(),
      newPassword: this.password
    }).subscribe({
      next: () => {
        this.busy = false;
        this.done = true;
        setTimeout(() => {
          void this.router.navigate(['/auth/login'], { queryParams: { reset: '1' } });
        }, 1500);
      },
      error: (err) => {
        this.busy = false;
        const msg = ApiService.errorMessage(err);
        this.error = msg;

        // If backend reports token expired or invalid, update state
        if (msg.toLowerCase().includes('invalid') || msg.toLowerCase().includes('expired')) {
          this.tokenExpired = true;
        }
      }
    });
  }
}