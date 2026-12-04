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
  /** Set once the password is accepted and the account needs its second factor. */
  protected mfaToken: string | null = null;
  protected code = '';
  protected useRecoveryCode = false;
  protected busy = false;
  protected error: string | null = null;
  protected readonly notice: string | null = this.readNotice();

  private readNotice(): string | null {
    const query = this.route.snapshot.queryParamMap;
    if (query.get('expired')) {
      return 'Your session expired. Please log in again.';
    }
    if (query.get('reset')) {
      return 'Your password has been updated. Please log in.';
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

    const phonePattern = /^\+?[0-9\s\-]+$/;
    if (!phonePattern.test(trimmedPhone)) {
      this.error = 'Invalid phone number or password.';
      return;
    }

    this.busy = true;
    this.error = null;

    this.auth.login(trimmedPhone, this.password).subscribe({
      next: (outcome) => {
        this.busy = false;
        if (outcome.kind === 'mfa') {
          this.mfaToken = outcome.mfaToken;
          this.password = '';
          return;
        }
        this.router.navigate(['/']);
      },
      error: (error) => {
        this.busy = false;
        this.error = ApiService.errorMessage(error);
      }
    });
  }

  onVerify(): void {
    if (this.busy || !this.mfaToken) {
      return;
    }

    this.busy = true;
    this.error = null;

    this.auth.verifyMfa(this.mfaToken, this.code.trim()).subscribe({
      next: () => {
        this.busy = false;
        this.router.navigate(['/']);
      },
      error: (error) => {
        this.busy = false;
        this.code = '';
        this.error = ApiService.errorMessage(error);
        // An expired or exhausted challenge means starting over with the password.
        if (error?.error?.code === 'auth.mfa_challenge_invalid') {
          this.mfaToken = null;
        }
      }
    });
  }

  toggleRecovery(): void {
    this.useRecoveryCode = !this.useRecoveryCode;
    this.code = '';
    this.error = null;
  }

  startOver(): void {
    this.mfaToken = null;
    this.code = '';
    this.error = null;
  }
}
