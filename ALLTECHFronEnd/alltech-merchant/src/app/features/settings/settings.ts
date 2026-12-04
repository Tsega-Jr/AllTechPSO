import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';

import { AuthService } from '../../core/services/auth.service';
import { ApiService } from '../../core/services/api.service';
import {
  EventNotificationPreferenceDto,
  MerchantPreferencesDto,
  PingTestResultDto
} from '../../shared/models/merchant';
import { PaymentMethods } from '../account/payment-methods/payment-methods';

export type SettingsTab =
  | 'change-password'
  | 'payment-preferences'
  | 'callback-urls'
  | 'payment-settings'
  | 'notification-retries';

@Component({
  selector: 'app-settings',
  imports: [CommonModule, FormsModule, PaymentMethods],
  templateUrl: './settings.html',
  styleUrl: './settings.scss'
})
export class Settings implements OnInit {
  protected readonly auth = inject(AuthService);
  private readonly api = inject(ApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  // ── Tab Navigation ─────────────────────────────────────────────────────
  protected activeTab: SettingsTab = 'change-password';

  // ── Default Event Channels Specification ───────────────────────────────
  readonly DEFAULT_EVENT_CHANNELS: EventNotificationPreferenceDto[] = [
    {
      eventKey: 'payment_succeeded',
      eventName: 'Payment Succeeded',
      description: 'Immediate alert when a customer completes payment through checkout or direct API.',
      emailEnabled: true,
      smsEnabled: true
    },
    {
      eventKey: 'payment_failed',
      eventName: 'Payment Failed',
      description: 'Notice when an attempted transaction is declined, expired, or cancelled by the provider.',
      emailEnabled: true,
      smsEnabled: false
    },
    {
      eventKey: 'refund_processed',
      eventName: 'Refund Processed',
      description: 'Confirmation alert when funds are refunded back to the customer payment method.',
      emailEnabled: true,
      smsEnabled: false
    },
    {
      eventKey: 'payout_processed',
      eventName: 'Payout Disbursed',
      description: 'Notice when automated or manual payout funds transfer completes to your settlement bank.',
      emailEnabled: true,
      smsEnabled: true
    },
    {
      eventKey: 'dispute_created',
      eventName: 'Dispute / Chargeback',
      description: 'High-priority alert when a customer challenges a charge or files a formal dispute.',
      emailEnabled: true,
      smsEnabled: true
    },
    {
      eventKey: 'settlement_digest',
      eventName: 'Daily Settlement Digest',
      description: 'Midnight summary digest covering 24h processed volume, settlement, and fee breakdown.',
      emailEnabled: true,
      smsEnabled: false
    },
    {
      eventKey: 'security_alert',
      eventName: 'Security & System Alerts',
      description: 'Immediate alerts on new device logins, password resets, or API key alterations.',
      emailEnabled: true,
      smsEnabled: true
    }
  ];

  // ── Payment & Regional Preferences ─────────────────────────────────────
  protected defaultLanguage = 'en';
  protected timezone = 'Africa/Addis_Ababa';
  protected dateFormat = 'DD/MM/YYYY';
  protected preferredCurrency = 'ETB';
  protected checkoutTimeout = '30';
  protected allowPartialRefunds = false;
  protected autoRetryFailed = true;

  protected prefsLoading = false;
  protected prefSaving = false;
  protected prefSaved = false;
  protected prefSaveError: string | null = null;

  // ── Notification Preferences & Matrix ──────────────────────────────────
  protected notificationEmail = '';
  protected notificationPhone = '';
  protected customerReceiptEmail = true;
  protected customerReceiptSms = false;
  protected eventChannels: EventNotificationPreferenceDto[] = [];

  protected notifSaving = false;
  protected notifSaved = false;
  protected notifSaveError: string | null = null;

  // ── Callback & Return URLs ─────────────────────────────────────────────
  protected callbackUrl = '';
  protected returnUrl = '';
  protected urlsSaving = false;
  protected urlsSaved = false;
  protected urlsSaveError: string | null = null;
  private urlsTimer: ReturnType<typeof setTimeout> | null = null;

  protected isTestingCallbackPing = false;
  protected callbackPingResult: PingTestResultDto | null = null;
  protected isTestingReturnPing = false;
  protected returnPingResult: PingTestResultDto | null = null;

  ngOnInit(): void {
    this.route.queryParams.subscribe((params) => {
      const tab = params['tab'];
      if (tab === 'settlement' || tab === 'settlement-account') {
        void this.router.navigate(['/account'], { queryParams: { tab: 'settlement' }, replaceUrl: true });
        return;
      } else if (tab === 'payment-preferences' || tab === 'preferences' || tab === 'payment' || tab === 'localization') {
        this.activeTab = 'payment-preferences';
      } else if (tab === 'callback-urls' || tab === 'callbacks' || tab === 'redirects' || tab === 'urls' || tab === 'return-url') {
        this.activeTab = 'callback-urls';
      } else if (tab === 'notification-retries' || tab === 'notifications' || tab === 'retries' || tab === 'receipts' || tab === 'alerts') {
        this.activeTab = 'notification-retries';
      } else if (tab === 'change-password' || tab === 'password' || tab === 'security' || tab === 'general') {
        this.activeTab = 'change-password';
      }
    });

    this.loadPreferences();
  }

  setTab(tab: SettingsTab): void {
    this.activeTab = tab;
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { tab },
      queryParamsHandling: 'merge'
    });
  }

  loadPreferences(): void {
    this.prefsLoading = true;
    this.api.get<MerchantPreferencesDto>('merchants/me/preferences').subscribe({
      next: (res) => {
        this.prefsLoading = false;
        if (res.data) {
          this.applyPreferences(res.data);
        } else {
          this.initFallbackPreferences();
        }
      },
      error: () => {
        this.prefsLoading = false;
        this.initFallbackPreferences();
      }
    });
  }

  private applyPreferences(data: MerchantPreferencesDto): void {
    this.defaultLanguage = data.language || 'en';
    this.timezone = data.timezone || 'Africa/Addis_Ababa';
    this.dateFormat = data.dateFormat || 'DD/MM/YYYY';
    this.preferredCurrency = data.preferredCurrency || 'ETB';
    this.checkoutTimeout = data.checkoutTimeout || '30';
    this.autoRetryFailed = data.autoRetryFailed ?? true;
    this.allowPartialRefunds = data.allowPartialRefunds ?? false;
    this.notificationEmail = data.notificationEmail ?? (this.auth.user()?.email || '');
    this.notificationPhone = data.notificationPhone ?? (this.auth.user()?.phone || '');
    this.customerReceiptEmail = data.customerReceiptEmail ?? true;
    this.customerReceiptSms = data.customerReceiptSms ?? false;
    this.callbackUrl = data.callbackUrl || '';
    this.returnUrl = data.returnUrl || '';

    const incomingMap = new Map((data.eventChannels || []).map((ch) => [ch.eventKey.toLowerCase(), ch]));
    this.eventChannels = this.DEFAULT_EVENT_CHANNELS.map((def) => {
      const match = incomingMap.get(def.eventKey.toLowerCase());
      return {
        eventKey: def.eventKey,
        eventName: def.eventName,
        description: def.description,
        emailEnabled: match !== undefined ? match.emailEnabled : def.emailEnabled,
        smsEnabled: match !== undefined ? match.smsEnabled : def.smsEnabled
      };
    });
  }

  private initFallbackPreferences(): void {
    this.notificationEmail = this.notificationEmail || this.auth.user()?.email || '';
    this.notificationPhone = this.notificationPhone || this.auth.user()?.phone || '';
    if (!this.eventChannels || this.eventChannels.length === 0) {
      this.eventChannels = this.DEFAULT_EVENT_CHANNELS.map((e) => ({ ...e }));
    }
  }

  private prefTimer: ReturnType<typeof setTimeout> | null = null;
  private notifTimer: ReturnType<typeof setTimeout> | null = null;

  savePreferences(): void {
    if (this.prefTimer) {
      clearTimeout(this.prefTimer);
      this.prefTimer = null;
    }
    this.prefSaving = true;
    this.prefSaved = false;
    this.prefSaveError = null;

    const payload: MerchantPreferencesDto = {
      language: this.defaultLanguage,
      timezone: this.timezone,
      dateFormat: this.dateFormat,
      preferredCurrency: this.preferredCurrency,
      checkoutTimeout: this.checkoutTimeout,
      autoRetryFailed: this.autoRetryFailed,
      allowPartialRefunds: this.allowPartialRefunds,
      notificationEmail: this.notificationEmail?.trim() || null,
      notificationPhone: this.notificationPhone?.trim() || null,
      customerReceiptEmail: this.customerReceiptEmail,
      customerReceiptSms: this.customerReceiptSms,
      eventChannels: this.eventChannels,
      callbackUrl: this.callbackUrl?.trim() || null,
      returnUrl: this.returnUrl?.trim() || null
    };

    if (this.auth.isDemo()) {
      setTimeout(() => {
        this.prefSaving = false;
        this.prefSaved = true;
        this.prefTimer = setTimeout(() => {
          this.prefSaved = false;
        }, 5000);
      }, 400);
      return;
    }

    this.api.put<MerchantPreferencesDto>('merchants/me/preferences', payload).subscribe({
      next: (res) => {
        this.prefSaving = false;
        this.prefSaved = true;
        if (res.data) {
          this.applyPreferences(res.data);
        }
        this.prefTimer = setTimeout(() => {
          this.prefSaved = false;
        }, 5000);
      },
      error: (err) => {
        this.prefSaving = false;
        this.prefSaveError = ApiService.errorMessage(err);
      }
    });
  }

  saveNotifications(): void {
    if (this.notifTimer) {
      clearTimeout(this.notifTimer);
      this.notifTimer = null;
    }
    this.notifSaving = true;
    this.notifSaved = false;
    this.notifSaveError = null;

    const payload: MerchantPreferencesDto = {
      language: this.defaultLanguage,
      timezone: this.timezone,
      dateFormat: this.dateFormat,
      preferredCurrency: this.preferredCurrency,
      checkoutTimeout: this.checkoutTimeout,
      autoRetryFailed: this.autoRetryFailed,
      allowPartialRefunds: this.allowPartialRefunds,
      notificationEmail: this.notificationEmail?.trim() || null,
      notificationPhone: this.notificationPhone?.trim() || null,
      customerReceiptEmail: this.customerReceiptEmail,
      customerReceiptSms: this.customerReceiptSms,
      eventChannels: this.eventChannels,
      callbackUrl: this.callbackUrl?.trim() || null,
      returnUrl: this.returnUrl?.trim() || null
    };

    if (this.auth.isDemo()) {
      setTimeout(() => {
        this.notifSaving = false;
        this.notifSaved = true;
        this.notifTimer = setTimeout(() => {
          this.notifSaved = false;
        }, 5000);
      }, 400);
      return;
    }

    this.api.put<MerchantPreferencesDto>('merchants/me/preferences', payload).subscribe({
      next: (res) => {
        this.notifSaving = false;
        this.notifSaved = true;
        if (res.data) {
          this.applyPreferences(res.data);
        }
        this.notifTimer = setTimeout(() => {
          this.notifSaved = false;
        }, 5000);
      },
      error: (err) => {
        this.notifSaving = false;
        this.notifSaveError = ApiService.errorMessage(err);
      }
    });
  }

  saveCallbackUrls(): void {
    if (this.urlsTimer) {
      clearTimeout(this.urlsTimer);
      this.urlsTimer = null;
    }
    this.urlsSaving = true;
    this.urlsSaved = false;
    this.urlsSaveError = null;

    const payload: MerchantPreferencesDto = {
      language: this.defaultLanguage,
      timezone: this.timezone,
      dateFormat: this.dateFormat,
      preferredCurrency: this.preferredCurrency,
      checkoutTimeout: this.checkoutTimeout,
      autoRetryFailed: this.autoRetryFailed,
      allowPartialRefunds: this.allowPartialRefunds,
      notificationEmail: this.notificationEmail?.trim() || null,
      notificationPhone: this.notificationPhone?.trim() || null,
      customerReceiptEmail: this.customerReceiptEmail,
      customerReceiptSms: this.customerReceiptSms,
      eventChannels: this.eventChannels,
      callbackUrl: this.callbackUrl?.trim() || null,
      returnUrl: this.returnUrl?.trim() || null
    };

    if (this.auth.isDemo()) {
      setTimeout(() => {
        this.urlsSaving = false;
        this.urlsSaved = true;
        this.urlsTimer = setTimeout(() => {
          this.urlsSaved = false;
        }, 5000);
      }, 400);
      return;
    }

    this.api.put<MerchantPreferencesDto>('merchants/me/preferences', payload).subscribe({
      next: (res) => {
        this.urlsSaving = false;
        this.urlsSaved = true;
        if (res.data) {
          this.applyPreferences(res.data);
        }
        this.urlsTimer = setTimeout(() => {
          this.urlsSaved = false;
        }, 5000);
      },
      error: (err) => {
        this.urlsSaving = false;
        this.urlsSaveError = ApiService.errorMessage(err);
      }
    });
  }

  testCallbackPing(): void {
    if (!this.callbackUrl || !this.callbackUrl.trim()) {
      this.callbackPingResult = {
        success: false,
        statusCode: null,
        message: 'Please enter a valid Callback URL before sending a test ping.',
        elapsedMilliseconds: 0
      };
      return;
    }

    this.isTestingCallbackPing = true;
    this.callbackPingResult = null;

    this.api.post<PingTestResultDto>('merchants/me/preferences/test-ping', {
      url: this.callbackUrl.trim(),
      httpMethod: 'POST'
    }).subscribe({
      next: (res) => {
        this.isTestingCallbackPing = false;
        this.callbackPingResult = res.data ?? {
          success: true,
          statusCode: 200,
          message: 'Test ping delivered successfully.',
          elapsedMilliseconds: 42
        };
      },
      error: (err) => {
        this.isTestingCallbackPing = false;
        this.callbackPingResult = {
          success: false,
          statusCode: err?.status || null,
          message: err?.error?.message || 'Failed to reach the callback URL destination.',
          elapsedMilliseconds: 0
        };
      }
    });
  }

  testReturnPing(): void {
    if (!this.returnUrl || !this.returnUrl.trim()) {
      this.returnPingResult = {
        success: false,
        statusCode: null,
        message: 'Please enter a valid Return URL before sending a test ping.',
        elapsedMilliseconds: 0
      };
      return;
    }

    this.isTestingReturnPing = true;
    this.returnPingResult = null;

    this.api.post<PingTestResultDto>('merchants/me/preferences/test-ping', {
      url: this.returnUrl.trim(),
      httpMethod: 'GET'
    }).subscribe({
      next: (res) => {
        this.isTestingReturnPing = false;
        this.returnPingResult = res.data ?? {
          success: true,
          statusCode: 200,
          message: 'Return URL probe delivered successfully.',
          elapsedMilliseconds: 38
        };
      },
      error: (err) => {
        this.isTestingReturnPing = false;
        this.returnPingResult = {
          success: false,
          statusCode: err?.status || null,
          message: err?.error?.message || 'Failed to reach the return URL destination.',
          elapsedMilliseconds: 0
        };
      }
    });
  }

  dismissCallbackPing(): void {
    this.callbackPingResult = null;
  }

  dismissReturnPing(): void {
    this.returnPingResult = null;
  }

  toggleAllEmails(enable: boolean): void {
    for (const ch of this.eventChannels) {
      ch.emailEnabled = enable;
    }
  }

  toggleAllSms(enable: boolean): void {
    for (const ch of this.eventChannels) {
      ch.smsEnabled = enable;
    }
  }

  // ── Change Password State ──────────────────────────────────────────────
  protected currentPassword = '';
  protected newPassword = '';
  protected confirmPassword = '';

  protected showCurrentPassword = false;
  protected showNewPassword = false;
  protected showConfirmPassword = false;

  protected currentPasswordTouched = false;
  protected confirmPasswordTouched = false;

  protected pwChangeBusy = false;
  protected pwChangeError: string | null = null;
  protected pwChangeSuccess = false;

  toggleShowCurrentPassword(): void {
    this.showCurrentPassword = !this.showCurrentPassword;
  }

  toggleShowNewPassword(): void {
    this.showNewPassword = !this.showNewPassword;
  }

  toggleShowConfirmPassword(): void {
    this.showConfirmPassword = !this.showConfirmPassword;
  }

  onCurrentPasswordBlur(): void {
    this.currentPasswordTouched = true;
  }

  onConfirmPasswordBlur(): void {
    this.confirmPasswordTouched = true;
  }

  get currentPasswordError(): string | null {
    if (!this.currentPasswordTouched) {
      return null;
    }
    if (!this.currentPassword || !this.currentPassword.trim()) {
      return 'Please enter your current password.';
    }
    return null;
  }

  // ── Live password requirement checks (mirrors backend PasswordPolicy) ───
  get pwMinLength(): boolean {
    return this.newPassword.length >= 10;
  }

  get pwHasUpper(): boolean {
    return /[A-Z]/.test(this.newPassword);
  }

  get pwHasLower(): boolean {
    return /[a-z]/.test(this.newPassword);
  }

  get pwHasDigit(): boolean {
    return /[0-9]/.test(this.newPassword);
  }

  get pwHasSymbol(): boolean {
    return /[^A-Za-z0-9]/.test(this.newPassword);
  }

  get pwValid(): boolean {
    return this.pwMinLength && this.pwHasUpper && this.pwHasLower && this.pwHasDigit && this.pwHasSymbol;
  }

  get isSameAsCurrent(): boolean {
    return Boolean(
      this.currentPassword &&
      this.newPassword &&
      this.currentPassword === this.newPassword
    );
  }

  get passwordsMatch(): boolean {
    return Boolean(
      this.newPassword &&
      this.confirmPassword &&
      this.newPassword === this.confirmPassword
    );
  }

  get confirmPasswordError(): string | null {
    if (!this.confirmPasswordTouched) {
      return null;
    }
    if (!this.confirmPassword) {
      return 'Please confirm your new password.';
    }
    if (this.newPassword !== this.confirmPassword) {
      return 'Passwords do not match.';
    }
    return null;
  }

  get canChangePassword(): boolean {
    return Boolean(
      this.currentPassword.trim() &&
      this.pwValid &&
      this.passwordsMatch &&
      !this.isSameAsCurrent &&
      !this.pwChangeBusy
    );
  }

  onChangePassword(): void {
    this.currentPasswordTouched = true;
    this.confirmPasswordTouched = true;

    if (!this.currentPassword.trim()) {
      this.pwChangeError = 'Please provide your current password.';
      return;
    }

    if (!this.pwValid) {
      this.pwChangeError = 'New password must be at least 10 characters and contain upper, lower, number, and special characters.';
      return;
    }

    if (this.isSameAsCurrent) {
      this.pwChangeError = 'The new password must be different from your current password.';
      return;
    }

    if (!this.passwordsMatch) {
      this.pwChangeError = 'New password and confirm password do not match.';
      return;
    }

    this.pwChangeBusy = true;
    this.pwChangeError = null;
    this.pwChangeSuccess = false;

    this.auth.changePassword(this.currentPassword, this.newPassword).subscribe({
      next: () => {
        this.pwChangeBusy = false;
        this.pwChangeSuccess = true;
        this.currentPassword = '';
        this.newPassword = '';
        this.confirmPassword = '';
        this.currentPasswordTouched = false;
        this.confirmPasswordTouched = false;
      },
      error: (err) => {
        this.pwChangeBusy = false;
        this.pwChangeError = ApiService.errorMessage(err);
      }
    });
  }
}