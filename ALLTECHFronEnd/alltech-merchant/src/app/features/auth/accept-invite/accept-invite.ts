import { Component, inject, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MerchantUserService } from '../../../core/services/merchant-user.service';
import { ApiService } from '../../../core/services/api.service';
import { ValidateInvitationResponse } from '../../../shared/models/merchant';

function normalizePhone(phone: string): string {
  let digits = (phone || '').trim().replace(/[^\d]/g, '');
  if (digits.startsWith('0')) {
    digits = '251' + digits.slice(1);
  }
  return digits;
}

function getSubscriberDigits(phone: string): string {
  const norm = normalizePhone(phone);
  if (norm.startsWith('251')) {
    return norm.slice(3);
  }
  return norm;
}

function isPhoneValid(phone: string): boolean {
  const n = normalizePhone(phone);
  if (!n || !/^\d+$/.test(n)) return false;
  return n.startsWith('251') && n.length === 12;
}

@Component({
  selector: 'app-accept-invite',
  imports: [FormsModule, RouterLink],
  templateUrl: './accept-invite.html',
  styles: [`
    .invite-single-line {
      display: flex;
      align-items: center;
      justify-content: center;
      flex-wrap: wrap;
      gap: 7px;
      margin: 2px 0 22px;
      font-size: 0.92rem;
      color: #059669;
      font-weight: 500;
      text-align: center;
      line-height: 1.4;
    }
    .invite-single-line .merchant-name {
      color: #047857;
      font-weight: 800;
      font-size: 1.05rem;
    }
    .invite-single-line .role-badge {
      display: inline-flex;
      align-items: center;
      gap: 5px;
      background: rgba(16, 185, 129, 0.12);
      color: #047857;
      font-size: 0.8rem;
      font-weight: 700;
      padding: 3px 10px;
      border-radius: 999px;
    }
    .form-grid {
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 0 16px;
    }
    .form-grid .full {
      grid-column: 1 / -1;
    }
    @media (max-width: 600px) {
      .form-grid {
        grid-template-columns: 1fr;
        gap: 0;
      }
    }
    .field input {
      height: 44px;
      padding: 10px 14px;
      font-size: 0.92rem;
      box-sizing: border-box;
    }
    .field input.input-error {
      border-color: #e05252 !important;
      box-shadow: 0 0 0 3px rgba(224, 82, 82, 0.14) !important;
    }
    .password-toggle-btn {
      position: absolute;
      right: 12px;
      top: 50%;
      transform: translateY(-50%);
      background: transparent;
      border: none;
      color: var(--xpay-gray-blue);
      cursor: pointer;
      padding: 4px;
      display: flex;
      align-items: center;
      justify-content: center;
      border-radius: 6px;
    }
    .field-error {
      display: flex;
      align-items: center;
      gap: 5px;
      margin-top: 5px;
      font-size: 0.76rem;
      color: #c0392b;
      font-weight: 500;
    }
    .field-match {
      display: flex;
      align-items: center;
      gap: 5px;
      margin-top: 5px;
      font-size: 0.76rem;
      color: #0e704a;
      font-weight: 600;
    }
    .password-feedback-row {
      margin-top: -4px;
      margin-bottom: 10px;
    }
    .pw-chips {
      display: flex;
      flex-wrap: wrap;
      gap: 6px;
      justify-content: center;
    }
    .pw-chip {
      display: inline-flex;
      align-items: center;
      gap: 4px;
      font-size: 0.72rem;
      font-weight: 500;
      padding: 3px 8px;
      border-radius: 999px;
      background: #f1f5f9;
      color: var(--xpay-text-muted);
      border: 1px solid #e2e8f0;
    }
    .pw-chip.ok {
      background: #e6f7ef;
      color: #0e704a;
      border-color: #a3e6be;
      font-weight: 600;
    }
  `]
})
export class AcceptInvite implements OnInit {
  private readonly userService = inject(MerchantUserService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected readonly token = this.route.snapshot.queryParamMap.get('token') ?? '';
  protected readonly emailParam = this.route.snapshot.queryParamMap.get('email') ?? '';

  protected invitation: ValidateInvitationResponse | null = null;
  protected validating = true;
  protected invalidLink = false;
  protected invalidReason = '';

  protected fullName = '';
  protected phone = '+251';
  protected password = '';
  protected confirmPassword = '';

  protected showPassword = false;
  protected busy = false;
  protected done = false;
  protected error: string | null = null;
  protected submitted = false;

  get subscriberDigits(): string {
    return getSubscriberDigits(this.phone);
  }

  get fullNameError(): string | null {
    if (!this.submitted) return null;
    const value = this.fullName.trim();
    if (!value) {
      return 'Full name is required.';
    }
    if (value.length < 2) {
      return 'Full name must be at least 2 characters long.';
    }
    return null;
  }

  get phoneError(): string | null {
    if (!this.submitted) return null;
    const sub = this.subscriberDigits;
    if (!sub || sub.length === 0) {
      return 'Phone number is required (+251 followed by 9 digits).';
    }
    if (sub.length < 9) {
      return `Incomplete: exactly 9 digits required after +251 (${sub.length}/9 entered).`;
    }
    if (sub.length > 9) {
      return 'Too many digits: exactly 9 digits required after +251.';
    }
    if (!isPhoneValid(this.phone)) {
      return 'Please enter a valid Ethiopian phone number starting with +251 followed by 9 digits.';
    }
    return null;
  }

  get pwMinLength(): boolean { return this.password.length >= 10; }
  get pwHasUpper(): boolean { return /[A-Z]/.test(this.password); }
  get pwHasLower(): boolean { return /[a-z]/.test(this.password); }
  get pwHasDigit(): boolean { return /[0-9]/.test(this.password); }
  get pwHasSymbol(): boolean { return /[^A-Za-z0-9]/.test(this.password); }
  get pwValid(): boolean { return this.pwMinLength && this.pwHasUpper && this.pwHasLower && this.pwHasDigit && this.pwHasSymbol; }

  get passwordError(): string | null {
    if (!this.submitted) return null;
    if (!this.password) {
      return 'Password is required.';
    }
    if (!this.pwValid) {
      return 'Password must be at least 10 characters and include uppercase, lowercase, a number, and a special character.';
    }
    return null;
  }

  get confirmPasswordError(): string | null {
    if (!this.submitted) return null;
    if (!this.confirmPassword) {
      return 'Please confirm your password.';
    }
    if (this.password !== this.confirmPassword) {
      return 'Passwords do not match.';
    }
    return null;
  }

  ngOnInit(): void {
    if (!this.token.trim()) {
      this.validating = false;
      this.invalidLink = true;
      this.invalidReason = 'Missing invitation token.';
      return;
    }

    this.userService.validateInvitation(this.token.trim()).subscribe({
      next: (res) => {
        this.validating = false;
        if (res.data) {
          this.invitation = res.data;
          if (res.data.fullName) {
            this.fullName = res.data.fullName;
          }
        } else {
          this.invalidLink = true;
          this.invalidReason = 'Invitation was not found.';
        }
      },
      error: (err) => {
        this.validating = false;
        this.invalidLink = true;
        this.invalidReason = ApiService.errorMessage(err);
      }
    });
  }

  onPhoneFocus(event: FocusEvent): void {
    const input = event.target as HTMLInputElement;
    if (!this.phone || !this.phone.startsWith('+251')) {
      this.phone = '+251';
    }
    setTimeout(() => {
      if (input.selectionStart !== null && input.selectionStart < 5) {
        input.setSelectionRange(input.value.length, input.value.length);
      }
    }, 0);
  }

  onPhoneKeyDown(event: KeyboardEvent): void {
    const input = event.target as HTMLInputElement;
    if (event.key === 'Backspace' && (input.selectionStart ?? 0) <= 5 && (input.selectionEnd ?? 0) <= 5) {
      event.preventDefault();
    }
  }

  onPhoneInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    const raw = input.value || '';
    const allDigits = raw.replace(/[^\d]/g, '');

    let subscriber = '';
    if (allDigits.startsWith('251')) {
      subscriber = allDigits.slice(3);
    } else if (allDigits.startsWith('0')) {
      subscriber = allDigits.slice(1);
    } else {
      subscriber = allDigits;
    }

    if (subscriber.length > 9) {
      subscriber = subscriber.slice(0, 9);
    }

    this.phone = '+251 ' + subscriber;
    input.value = this.phone;
  }

  onSubmit(): void {
    if (this.busy || this.invalidLink || !this.invitation) {
      return;
    }

    this.submitted = true;
    this.error = null;

    if (this.fullNameError) {
      this.error = this.fullNameError;
      return;
    }

    if (this.phoneError) {
      this.error = this.phoneError;
      return;
    }

    if (this.passwordError) {
      this.error = this.passwordError;
      return;
    }

    if (this.confirmPasswordError) {
      this.error = this.confirmPasswordError;
      return;
    }

    this.busy = true;
    this.error = null;

    const normalizedDigits = normalizePhone(this.phone);
    const payloadPhone = normalizedDigits ? `+${normalizedDigits}` : this.phone.trim();
    const encode = (value: string) => btoa(unescape(encodeURIComponent(value)));

    this.userService.acceptInvitation({
      token: this.token,
      fullName: this.fullName.trim(),
      phone: encode(payloadPhone),
      password: encode(this.password)
    }).subscribe({
      next: () => {
        this.busy = false;
        this.done = true;
        setTimeout(() => {
          void this.router.navigate(['/auth/login'], {
            queryParams: { invited: '1', phone: payloadPhone }
          });
        }, 1600);
      },
      error: (err) => {
        this.busy = false;
        this.error = ApiService.errorMessage(err);
      }
    });
  }
}
