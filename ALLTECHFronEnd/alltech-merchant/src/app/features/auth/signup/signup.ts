import { Component, inject, OnInit, AfterViewInit, OnDestroy, NgZone } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';

import { ApiService } from '../../../core/services/api.service';
import { AuthService } from '../../../core/services/auth.service';
import { ApplyMerchantRequest, BotProtectionConfigDto, MerchantDto } from '../../../shared/models/merchant';

export const REGISTERED_MERCHANT_STORAGE_KEY = 'xpay_merchant_application_draft';

// Mirrors backend PhoneRules & PasswordPolicy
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
  // Ethiopian numbers: "251" + 9 subscriber digits = exactly 12 digits.
  return n.startsWith('251') && n.length === 12;
}

@Component({
  selector: 'app-signup',
  imports: [FormsModule, RouterLink],
  templateUrl: './signup.html',
  styleUrl: './signup.scss'
})
export class Signup implements OnInit, AfterViewInit, OnDestroy {
  private readonly api = inject(ApiService);
  private readonly zone = inject(NgZone);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected submitted = false;
  protected busy = false;
  protected error: string | null = null;

  protected fullName = '';
  protected businessName = '';
  protected email = '';
  protected phone = '+251 ';
  protected phoneTouched = false;


  // Bot Protection (Cloudflare Turnstile) State - Disabled
  protected captchaToken: string | null = null;
  protected botProtectionSiteKey = '1x00000000000000000000AA';
  protected botProtectionEnabled = false;
  protected turnstileWidgetId: string | null = null;
  private turnstileCheckInterval: any = null;

  protected password = '';
  protected confirmPassword = '';
  protected showPassword = false;
  protected showConfirmPassword = false;
  protected confirmPasswordTouched = false;

  protected resultMerchant: MerchantDto | null = null;

  ngOnInit(): void {
    // Bot protection disabled for simple signup
    this.botProtectionEnabled = false;
  }

  ngAfterViewInit(): void {
    this.renderTurnstile();
  }

  ngOnDestroy(): void {
    if (this.turnstileCheckInterval) {
      clearInterval(this.turnstileCheckInterval);
    }
    if (this.turnstileWidgetId && (window as any).turnstile) {
      try {
        (window as any).turnstile.remove(this.turnstileWidgetId);
      } catch {}
    }
  }

  private renderTurnstile(): void {
    if (!this.botProtectionEnabled || this.turnstileWidgetId) return;

    const tryRender = () => {
      const container = document.getElementById('turnstile-container');
      const turnstile = (window as any).turnstile;
      if (container && turnstile && !this.turnstileWidgetId) {
        try {
          this.turnstileWidgetId = turnstile.render('#turnstile-container', {
            sitekey: this.botProtectionSiteKey,
            theme: 'light',
            callback: (token: string) => {
              this.zone.run(() => {
                this.captchaToken = token;
                this.error = null;
              });
            },
            'expired-callback': () => {
              this.zone.run(() => {
                this.captchaToken = null;
              });
            },
            'error-callback': () => {
              this.zone.run(() => {
                this.captchaToken = null;
              });
            }
          });

          if (this.turnstileCheckInterval) {
            clearInterval(this.turnstileCheckInterval);
            this.turnstileCheckInterval = null;
          }
        } catch (e) {
          // Retry on next interval if DOM not ready
        }
      }
    };

    tryRender();
    if (!this.turnstileWidgetId && !this.turnstileCheckInterval) {
      this.turnstileCheckInterval = setInterval(tryRender, 400);
    }
  }


  toggleShowPassword(): void {
    this.showPassword = !this.showPassword;
  }

  toggleShowConfirmPassword(): void {
    this.showConfirmPassword = !this.showConfirmPassword;
  }

  // ── Phone formatting & strict 12-digit blur validation ──────────────────
  onPhoneFocus(event: FocusEvent): void {
    const input = event.target as HTMLInputElement;
    if (!this.phone || !this.phone.startsWith('+251')) {
      this.phone = '+251 ';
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

  onPhoneBlur(): void {
    this.phoneTouched = true;
  }

  get subscriberDigits(): string {
    return getSubscriberDigits(this.phone);
  }

  get phoneError(): string | null {
    if (!this.phoneTouched) return null;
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
    return null;
  }

  get isPhoneValid(): boolean {
    return isPhoneValid(this.phone);
  }

  // ── Password confirmation checks ───────────────────────────────────────
  onConfirmPasswordBlur(): void {
    this.confirmPasswordTouched = true;
  }

  get passwordsMatch(): boolean {
    return Boolean(this.password && this.confirmPassword && this.password === this.confirmPassword);
  }

  get confirmPasswordError(): string | null {
    if (!this.confirmPasswordTouched) return null;
    if (!this.confirmPassword) {
      return 'Please confirm your password.';
    }
    if (this.password !== this.confirmPassword) {
      return 'Passwords do not match.';
    }
    return null;
  }

  // ── Live password requirement checks (mirrors PasswordPolicy) ──────────
  get pwMinLength(): boolean { return this.password.length >= 10; }
  get pwHasUpper(): boolean  { return /[A-Z]/.test(this.password); }
  get pwHasLower(): boolean  { return /[a-z]/.test(this.password); }
  get pwHasDigit(): boolean  { return /[0-9]/.test(this.password); }
  get pwHasSymbol(): boolean { return /[^A-Za-z0-9]/.test(this.password); }
  get pwValid(): boolean     { return this.pwMinLength && this.pwHasUpper && this.pwHasLower && this.pwHasDigit && this.pwHasSymbol; }

  onSubmit(): void {
    if (this.busy) {
      return;
    }

    this.phoneTouched = true;
    this.confirmPasswordTouched = true;

    // Client-side guard: phone
    if (!isPhoneValid(this.phone)) {
      const sub = this.subscriberDigits;
      this.error = `Please enter a valid phone number: exactly 9 digits after +251 (${sub.length}/9 entered).`;
      return;
    }

    // Client-side guard: password
    if (!this.pwValid) {
      this.error = 'Password must be at least 10 characters and include uppercase, lowercase, a number, and a special character.';
      return;
    }

    // Client-side guard: password confirmation
    if (this.password !== this.confirmPassword) {
      this.error = 'Passwords do not match.';
      return;
    }

    this.busy = true;
    this.error = null;

    const normalizedDigits = normalizePhone(this.phone);
    const payloadPhone = normalizedDigits ? `+${normalizedDigits}` : this.phone.trim();
    const encode = (value: string) => btoa(unescape(encodeURIComponent(value)));

    const payload: ApplyMerchantRequest = {
      fullName: this.fullName.trim(),
      businessName: this.businessName.trim(),
      email: this.email.trim() || null,
      phone: encode(payloadPhone),
      tin: null,
      password: encode(this.password),
      registerOrganization: false,
      organizationName: null,
      organizationLegalName: null,
      organizationCountry: null,
      isDraft: true,
      captchaToken: this.captchaToken
    };

    this.api.post<MerchantDto>('merchants/apply', payload).subscribe({
      next: (res) => {
        this.busy = false;
        this.submitted = true;
        this.resultMerchant = res.data ?? null;
        if (this.resultMerchant) {
          try {
            sessionStorage.setItem(REGISTERED_MERCHANT_STORAGE_KEY, JSON.stringify(this.resultMerchant));
          } catch {}
        }
      },
      error: (err) => {
        this.busy = false;
        this.error = ApiService.errorMessage(err);
        if (this.turnstileWidgetId && (window as any).turnstile) {
          try {
            (window as any).turnstile.reset(this.turnstileWidgetId);
            this.captchaToken = null;
          } catch {}
        }
      }
    });
  }
}