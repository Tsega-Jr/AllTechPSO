import { Component, OnInit, OnDestroy, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { CheckoutService } from '../../core/services/checkout.service';
import { PaymentIntent } from '../../shared/models/checkout.models';
import { 
  TRANSLATIONS, 
  SupportedLang, 
  CheckoutTranslations 
} from '../../core/i18n/checkout.translations';

export type PaymentMethodType = 'wallet' | 'card' | 'bank' | 'qr';

export interface MethodTab {
  id: PaymentMethodType;
  label: string;
  sub: string;
}

export interface GatewayOption {
  code: string;
  name: string;
  logoUrl: string;
  sublabel: string;
  badge?: string;
}

@Component({
  selector: 'app-checkout',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './checkout.html',
  styleUrl: './checkout.scss'
})
export class Checkout implements OnInit, OnDestroy {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly checkoutService = inject(CheckoutService);

  intentId = '';
  intent: PaymentIntent | null = null;
  activeMethod: PaymentMethodType = 'wallet';
  selectedGateway = 'TELEBIRR';

  // Form inputs
  payerName = '';
  nameError = '';
  nameTouched = false;

  payerPhone = '';
  phoneError = '';
  phoneTouched = false;

  payerEmail = '';
  emailError = '';
  emailTouched = false;

  // Card form inputs & validation
  cardholderName = '';
  cardholderNameError = '';
  cardholderNameTouched = false;
  cardNumber = '';
  cardNumberError = '';
  cardNumberTouched = false;
  cardExpiry = '';
  cardExpiryError = '';
  cardExpiryTouched = false;
  cardCvv = '';
  cardCvvError = '';
  cardCvvTouched = false;
  detectedCardBrand: 'visa' | 'mastercard' | 'amex' | 'discover' | 'generic' = 'generic';
  isCardNumberLuhnValid = false;

  accountNumber = '';

  isLoading = true;
  isSubmitting = false;
  errorMessage = '';
  isInvalidSession = false;
  sessionErrorMessage = '';

  // USSD Push Polling & Waiting State
  isWaitingUssd = false;
  ussdCountdown = 90;
  private ussdPollInterval: any = null;
  private ussdCountdownInterval: any = null;

  // Session Expiration Timer
  sessionTimeRemaining = '';
  isSessionExpired = false;
  private sessionTimer: any = null;

  // Internationalization / Localization
  currentLang: SupportedLang = 'en';

  get tr(): CheckoutTranslations {
    return TRANSLATIONS[this.currentLang];
  }

  switchLanguage(lang: SupportedLang): void {
    this.currentLang = lang;
  }

  get methods(): MethodTab[] {
    const t = this.tr;
    return [
      { id: 'wallet', label: t.tabWallet, sub: t.tabWalletSub },
      { id: 'card', label: t.tabCard, sub: t.tabCardSub },
      { id: 'bank', label: t.tabBank, sub: t.tabBankSub },
      { id: 'qr', label: t.tabQr, sub: t.tabQrSub }
    ];
  }

  readonly walletGateways: GatewayOption[] = [
    { code: 'TELEBIRR', name: 'Telebirr', logoUrl: '/assets/telebirr.png', sublabel: 'Telebirr' },
    { code: 'CBEBIRR', name: 'CBE Birr', logoUrl: '/assets/cbe-birr.png', sublabel: 'CBE Birr' },
    { code: 'MPESA', name: 'M-PESA', logoUrl: '/assets/mpesa.webp', sublabel: 'M-PESA' }
  ];

  readonly bankGateways: GatewayOption[] = [
    { code: 'CBE', name: 'Commercial Bank of Ethiopia', logoUrl: '/assets/cbe.png', sublabel: 'Commercial Bank' },
    { code: 'AWASH', name: 'Awash Bank', logoUrl: '/assets/awash.png', sublabel: 'Awash Bank' },
    { code: 'AMHARA', name: 'Amhara Bank', logoUrl: '/assets/amhara.png', sublabel: 'Amhara Bank' }
  ];

  readonly cardGateways: GatewayOption[] = [
    { code: 'VISA', name: 'Visa', logoUrl: '', sublabel: 'Visa' },
    { code: 'MASTERCARD', name: 'Mastercard', logoUrl: '', sublabel: 'Mastercard' }
  ];

  ngOnInit(): void {
    this.intentId = this.route.snapshot.paramMap.get('id') || '';
    if (!this.intentId || this.intentId === 'demo') {
      this.loadDemoFallback();
      return;
    }

    this.checkoutService.getIntent(this.intentId).subscribe({
      next: (data) => {
        this.intent = data;
        if (data.customerName) {
          this.payerName = data.customerName;
        }
        if (data.customerEmail) {
          this.payerEmail = data.customerEmail;
        }
        this.payerPhone = this.extractLocalDigits(data.customerPhone || '');
        this.isLoading = false;
        this.startSessionTimer(data.expiresAtUtc);
      },
      error: (err) => {
        this.isLoading = false;
        this.isInvalidSession = true;
        this.sessionErrorMessage = err?.error?.error?.message 
          || 'The payment session or merchant could not be verified.';
      }
    });
  }

  ngOnDestroy(): void {
    this.stopUssdPolling();
    this.clearSessionTimer();
  }

  setMethod(method: PaymentMethodType): void {
    this.activeMethod = method;
    if (method === 'wallet') this.selectedGateway = 'TELEBIRR';
    if (method === 'card') this.selectedGateway = 'VISA';
    if (method === 'bank') this.selectedGateway = 'CBE';
    if (method === 'qr') this.selectedGateway = 'QR';
    this.errorMessage = '';
  }

  setGateway(code: string): void {
    this.selectedGateway = code;
    this.errorMessage = '';
    if (this.payerPhone) {
      this.validatePhone();
    }
  }

  onNameInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.payerName = input.value;
    if (this.nameTouched) {
      this.validateName();
    }
  }

  onNameBlur(): void {
    this.nameTouched = true;
    this.validateName();
  }

  validateName(): boolean {
    const trimmed = this.payerName.trim();
    if (!trimmed) {
      this.nameError = this.nameTouched ? this.tr.nameError : '';
      return false;
    }
    if (trimmed.length < 2) {
      this.nameError = this.tr.nameError;
      return false;
    }
    this.nameError = '';
    return true;
  }

  onEmailInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.payerEmail = input.value;
    if (this.emailTouched) {
      this.validateEmail();
    }
  }

  onEmailBlur(): void {
    this.emailTouched = true;
    this.validateEmail();
  }

  validateEmail(): boolean {
    const trimmed = this.payerEmail.trim();
    if (!trimmed) {
      this.emailError = '';
      return true; // Optional field
    }
    const emailPattern = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
    if (!emailPattern.test(trimmed)) {
      this.emailError = this.tr.emailError;
      return false;
    }
    this.emailError = '';
    return true;
  }

  onPhoneInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    let raw = input.value.replace(/\D/g, '');

    // Strip pasted 251 international country code if present
    if (raw.startsWith('251') && raw.length > 9) {
      raw = raw.substring(3);
    }

    // Limit length: 10 digits if starting with 0, otherwise 9 digits
    const maxLen = raw.startsWith('0') ? 10 : 9;
    raw = raw.slice(0, maxLen);

    this.payerPhone = raw;
    input.value = raw;
    this.validatePhone();
  }

  onPhoneBlur(): void {
    this.phoneTouched = true;
    this.validatePhone();
  }

  validatePhone(): boolean {
    const digits = this.payerPhone.trim();
    if (!digits) {
      this.phoneError = this.phoneTouched ? 'Phone number is required.' : '';
      return false;
    }

    const err = this.checkGatewayPhonePrefix(digits, this.selectedGateway);
    if (err) {
      this.phoneError = err;
      return false;
    }

    const requiredLen = digits.startsWith('0') ? 10 : 9;
    if (digits.length < requiredLen) {
      this.phoneError = `Number must be ${requiredLen} digits (${requiredLen === 10 ? 'starts with 0' : '9 digits'}).`;
      return false;
    }

    this.phoneError = '';
    return true;
  }

  private checkGatewayPhonePrefix(digits: string, gateway: string): string | null {
    if (gateway === 'TELEBIRR') {
      if (digits.startsWith('7') || digits.startsWith('07')) {
        return 'Telebirr numbers must begin with 09 or 9 (Ethio Telecom).';
      }
      if (!digits.startsWith('9') && !digits.startsWith('09')) {
        return 'Telebirr numbers must begin with 09 or 9.';
      }
    } else if (gateway === 'MPESA') {
      if (digits.startsWith('9') || digits.startsWith('09')) {
        return 'M-PESA numbers must begin with 07 or 7 (Safaricom).';
      }
      if (!digits.startsWith('7') && !digits.startsWith('07')) {
        return 'M-PESA numbers must begin with 07 or 7.';
      }
    } else if (gateway === 'CBEBIRR') {
      const validPrefix = digits.startsWith('9') || digits.startsWith('09') ||
                          digits.startsWith('7') || digits.startsWith('07');
      if (!validPrefix) {
        return 'CBE Birr accepts Ethio Telecom (09/9) or Safaricom (07/7).';
      }
    }
    return null;
  }

  get normalizedPayerPhone(): string {
    const raw = this.payerPhone.replace(/^0+/, '');
    return raw ? `+251${raw}` : '';
  }

  getPhonePlaceholder(): string {
    return this.selectedGateway === 'MPESA' ? '712 345 678' : '912 345 678';
  }

  getPhoneHint(): string {
    if (this.selectedGateway === 'MPESA') {
      return this.tr.phoneHintMpesa;
    }
    if (this.selectedGateway === 'CBEBIRR') {
      return this.tr.phoneHintCbe;
    }
    return this.tr.phoneHintTelebirr;
  }

  private extractLocalDigits(phone: string): string {
    let clean = phone.replace(/\D/g, '');
    if (clean.startsWith('251') && clean.length > 9) {
      clean = clean.substring(3);
    }
    return clean.slice(0, clean.startsWith('0') ? 10 : 9);
  }

  getSelectedGatewayName(): string {
    if (this.activeMethod === 'wallet') {
      const found = this.walletGateways.find(g => g.code === this.selectedGateway);
      return found ? found.name : 'Mobile Wallet';
    }
    if (this.activeMethod === 'bank') {
      const found = this.bankGateways.find(g => g.code === this.selectedGateway);
      return found ? found.name : 'Commercial Bank';
    }
    return '';
  }

  // Card input handlers & validators
  onCardNameInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.cardholderName = input.value;
    if (this.cardholderNameTouched) {
      this.validateCardholderName();
    }
  }

  onCardNameBlur(): void {
    this.cardholderNameTouched = true;
    this.validateCardholderName();
  }

  validateCardholderName(): boolean {
    const trimmed = this.cardholderName.trim();
    if (!trimmed) {
      this.cardholderNameError = this.cardholderNameTouched ? 'Cardholder name is required.' : '';
      return false;
    }
    if (trimmed.length < 3) {
      this.cardholderNameError = 'Name must be at least 3 characters.';
      return false;
    }
    this.cardholderNameError = '';
    return true;
  }

  onCardNumberInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    const rawDigits = input.value.replace(/\D/g, '');
    this.detectedCardBrand = this.detectCardBrand(rawDigits);

    const maxDigits = this.detectedCardBrand === 'amex' ? 15 : 16;
    const limitedDigits = rawDigits.slice(0, maxDigits);

    this.cardNumber = this.formatCardNumber(limitedDigits, this.detectedCardBrand);
    input.value = this.cardNumber;

    this.isCardNumberLuhnValid = this.isValidLuhn(limitedDigits);
    if (this.cardNumberTouched) {
      this.validateCardNumber();
    }
  }

  onCardNumberBlur(): void {
    this.cardNumberTouched = true;
    this.validateCardNumber();
  }

  validateCardNumber(): boolean {
    const digits = this.cardNumber.replace(/\D/g, '');
    if (!digits) {
      this.cardNumberError = this.cardNumberTouched ? 'Card number is required.' : '';
      this.isCardNumberLuhnValid = false;
      return false;
    }
    const requiredLength = this.detectedCardBrand === 'amex' ? 15 : 16;
    if (digits.length < requiredLength) {
      this.cardNumberError = `Card number must be ${requiredLength} digits.`;
      this.isCardNumberLuhnValid = false;
      return false;
    }
    if (!this.isValidLuhn(digits)) {
      this.cardNumberError = 'Invalid card number checksum (Luhn check failed).';
      this.isCardNumberLuhnValid = false;
      return false;
    }
    this.cardNumberError = '';
    this.isCardNumberLuhnValid = true;
    return true;
  }

  detectCardBrand(digits: string): 'visa' | 'mastercard' | 'amex' | 'discover' | 'generic' {
    if (!digits) return 'generic';
    if (digits.startsWith('4')) return 'visa';
    if (/^(5[1-5]|222[1-9]|22[3-9]\d|2[3-6]\d{2}|27[01]\d|2720)/.test(digits)) return 'mastercard';
    if (/^3[47]/.test(digits)) return 'amex';
    if (/^(6011|65|64[4-9])/.test(digits)) return 'discover';
    return 'generic';
  }

  private formatCardNumber(digits: string, brand: string): string {
    if (brand === 'amex') {
      const part1 = digits.slice(0, 4);
      const part2 = digits.slice(4, 10);
      const part3 = digits.slice(10, 15);
      return [part1, part2, part3].filter(Boolean).join(' ');
    }
    const chunks = digits.match(/.{1,4}/g);
    return chunks ? chunks.join(' ') : digits;
  }

  private isValidLuhn(digits: string): boolean {
    if (digits.length < 13 || digits.length > 19) return false;
    let sum = 0;
    let isEvenDigit = false;
    for (let idx = digits.length - 1; idx >= 0; idx--) {
      let digit = parseInt(digits.charAt(idx), 10);
      if (isNaN(digit)) return false;
      if (isEvenDigit) {
        digit *= 2;
        if (digit > 9) digit -= 9;
      }
      sum += digit;
      isEvenDigit = !isEvenDigit;
    }
    return sum % 10 === 0;
  }

  onCardExpiryInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    let raw = input.value.replace(/\D/g, '').slice(0, 4);
    if (raw.length >= 2) {
      raw = raw.slice(0, 2) + '/' + raw.slice(2);
    }
    this.cardExpiry = raw;
    input.value = raw;
    if (this.cardExpiryTouched) {
      this.validateCardExpiry();
    }
  }

  onCardExpiryBlur(): void {
    this.cardExpiryTouched = true;
    this.validateCardExpiry();
  }

  validateCardExpiry(): boolean {
    const raw = this.cardExpiry.trim();
    if (!raw) {
      this.cardExpiryError = this.cardExpiryTouched ? 'Expiry date is required.' : '';
      return false;
    }
    const parts = raw.split('/');
    if (parts.length !== 2 || parts[0].length !== 2 || parts[1].length !== 2) {
      this.cardExpiryError = 'Format must be MM/YY.';
      return false;
    }
    const month = parseInt(parts[0], 10);
    const year = parseInt(`20${parts[1]}`, 10);
    if (isNaN(month) || month < 1 || month > 12) {
      this.cardExpiryError = 'Invalid month (01 - 12).';
      return false;
    }
    const now = new Date();
    const expiryDate = new Date(year, month, 0, 23, 59, 59);
    if (expiryDate < now) {
      this.cardExpiryError = 'Card has expired.';
      return false;
    }
    this.cardExpiryError = '';
    return true;
  }

  onCardCvvInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    const maxLen = this.detectedCardBrand === 'amex' ? 4 : 3;
    const digits = input.value.replace(/\D/g, '').slice(0, maxLen);
    this.cardCvv = digits;
    input.value = digits;
    if (this.cardCvvTouched) {
      this.validateCardCvv();
    }
  }

  onCardCvvBlur(): void {
    this.cardCvvTouched = true;
    this.validateCardCvv();
  }

  validateCardCvv(): boolean {
    const digits = this.cardCvv.trim();
    const requiredLength = this.detectedCardBrand === 'amex' ? 4 : 3;
    if (!digits) {
      this.cardCvvError = this.cardCvvTouched ? 'CVV is required.' : '';
      return false;
    }
    if (digits.length < requiredLength) {
      this.cardCvvError = `CVV must be ${requiredLength} digits.`;
      return false;
    }
    this.cardCvvError = '';
    return true;
  }

  validateCardForm(): boolean {
    this.cardholderNameTouched = true;
    this.cardNumberTouched = true;
    this.cardExpiryTouched = true;
    this.cardCvvTouched = true;
    const isNameValid = this.validateCardholderName();
    const isNumberValid = this.validateCardNumber();
    const isExpiryValid = this.validateCardExpiry();
    const isCvvValid = this.validateCardCvv();
    return isNameValid && isNumberValid && isExpiryValid && isCvvValid;
  }

  submitPayment(): void {
    if (!this.intent) return;

    if (this.activeMethod === 'qr') {
      this.router.navigate(['/qr', this.intentId]);
      return;
    }

    // Validate Customer Name (Mandatory) & Email (Optional)
    this.nameTouched = true;
    this.emailTouched = true;
    const isNameValid = this.validateName();
    const isEmailValid = this.validateEmail();

    if (!isNameValid) {
      this.errorMessage = this.nameError || 'Please enter your full name.';
      return;
    }

    if (!isEmailValid) {
      this.errorMessage = this.emailError || 'Please enter a valid email address.';
      return;
    }

    if (this.activeMethod === 'card') {
      if (!this.validateCardForm()) {
        this.errorMessage = 'Please correct the card details before proceeding.';
        return;
      }
    }

    if (this.activeMethod === 'wallet') {
      this.phoneTouched = true;
      if (!this.validatePhone()) {
        this.errorMessage = this.phoneError || 'Please enter a valid phone number.';
        return;
      }
    }

    this.isSubmitting = true;
    this.errorMessage = '';

    if (this.intent.id.startsWith('demo')) {
      if (this.activeMethod === 'wallet') {
        this.isWaitingUssd = true;
        this.ussdCountdown = 90;
        this.ussdCountdownInterval = setInterval(() => {
          this.ussdCountdown--;
        }, 1000);

        setTimeout(() => {
          this.stopUssdPolling();
          this.isWaitingUssd = false;
          this.isSubmitting = false;
          this.router.navigate(['/success', this.intentId]);
        }, 3800);
        return;
      }

      setTimeout(() => {
        this.isSubmitting = false;
        this.router.navigate(['/success', this.intentId]);
      }, 700);
      return;
    }

    this.checkoutService.pay(this.intent.id, {
      providerCode: this.selectedGateway,
      payerPhone: this.normalizedPayerPhone || this.payerPhone,
      payerName: this.payerName.trim() || undefined,
      payerEmail: this.payerEmail.trim() || undefined
    }).subscribe({
      next: (res) => {
        this.isSubmitting = false;
        if (this.activeMethod === 'wallet') {
          this.startUssdWaiting(this.intent!.id);
        } else if (res.redirectUrl && res.redirectUrl.startsWith('http')) {
          window.location.href = res.redirectUrl;
        } else {
          this.router.navigate(['/success', this.intentId]);
        }
      },
      error: (err) => {
        this.isSubmitting = false;
        if (err.status === 0 || err.status === 504 || err.status === 502) {
          // Provider status is unknown — never guess success (RAD §16 / AT-002).
          // The pending page polls the real status and routes to the truth.
          this.router.navigate(['/pending', this.intent!.id]);
          return;
        }
        this.errorMessage = err?.error?.error?.message ||
          'Payment could not be completed. Please verify details and try again.';
      }
    });
  }

  /** Sandbox-only: completes a test intent so the wallet poll moves to success. */
  simulateApproval(): void {
    if (!this.intent?.isSandbox) return;
    this.checkoutService.simulateSuccess(this.intent.id).subscribe({
      next: () => { /* the USSD poll observes the succeeded status and routes to success */ },
      error: (err) => {
        this.errorMessage = err?.error?.error?.message || 'Simulated approval failed.';
      }
    });
  }

  startUssdWaiting(intentId: string): void {
    this.isWaitingUssd = true;
    this.ussdCountdown = 90;
    this.stopUssdPolling();

    this.ussdCountdownInterval = setInterval(() => {
      this.ussdCountdown--;
      if (this.ussdCountdown <= 0) {
        this.stopUssdPolling();
        this.isWaitingUssd = false;
        this.errorMessage = 'Authorization request timed out. Please try again.';
      }
    }, 1000);

    this.ussdPollInterval = setInterval(() => {
      this.checkoutService.getIntent(intentId).subscribe({
        next: (intent) => {
          if (this.isPaymentSuccessful(intent.status)) {
            this.stopUssdPolling();
            this.router.navigate(['/success', intentId]);
          } else if (this.isPaymentFailed(intent.status)) {
            this.stopUssdPolling();
            this.isWaitingUssd = false;
            this.errorMessage = 'Payment was cancelled or failed. Please try again.';
          }
        },
        error: () => {
          // Keep polling silently on transient network blips
        }
      });
    }, 3000);
  }

  cancelUssdWaiting(): void {
    this.stopUssdPolling();
    this.isWaitingUssd = false;
    this.isSubmitting = false;
  }

  stopUssdPolling(): void {
    if (this.ussdPollInterval) {
      clearInterval(this.ussdPollInterval);
      this.ussdPollInterval = null;
    }
    if (this.ussdCountdownInterval) {
      clearInterval(this.ussdCountdownInterval);
      this.ussdCountdownInterval = null;
    }
  }

  private isPaymentSuccessful(status: number | string): boolean {
    if (typeof status === 'number') return status === 4;
    const s = String(status).toLowerCase();
    return s === 'success' || s === 'succeeded' || s === 'completed';
  }

  private isPaymentFailed(status: number | string): boolean {
    if (typeof status === 'number') return status === 5 || status === 6 || status === 7;
    const s = String(status).toLowerCase();
    return s === 'failed' || s === 'expired' || s === 'cancelled' || s === 'canceled';
  }

  private startSessionTimer(expiresAtIso: string): void {
    if (!expiresAtIso) return;
    this.clearSessionTimer();
    const tick = () => {
      const diff = parseUtc(expiresAtIso) - Date.now();
      if (diff <= 0) {
        this.sessionTimeRemaining = '00:00';
        this.isSessionExpired = true;
        this.clearSessionTimer();
        return;
      }
      const mins = Math.floor(diff / 60000);
      const secs = Math.floor((diff % 60000) / 1000);
      this.sessionTimeRemaining = `${mins.toString().padStart(2, '0')}:${secs.toString().padStart(2, '0')}`;
    };
    tick();
    this.sessionTimer = setInterval(tick, 1000);
  }

  private clearSessionTimer(): void {
    if (this.sessionTimer) {
      clearInterval(this.sessionTimer);
      this.sessionTimer = null;
    }
  }

  get formattedAmount(): string {
    if (!this.intent) return '0.00 ETB';
    const amount = (this.intent.amountMinorUnits || 0) / 100.0;
    return `${amount.toLocaleString('en-US', { minimumFractionDigits: 2 })} ${this.intent.currency || 'ETB'}`;
  }

  get merchantLogo(): string {
    return this.intent?.branding?.logoUrl || '/alltech-logo.svg';
  }

  get merchantDisplayName(): string {
    return this.intent?.branding?.businessName || this.intent?.merchantName || this.intent?.title || 'Vertex Technologies PLC';
  }

  get isVerifiedMerchant(): boolean {
    return this.intent?.branding?.isVerified ?? true;
  }

  get primaryColor(): string {
    return this.intent?.branding?.primaryColor || '#0088cc';
  }

  get accentColor(): string {
    return this.intent?.branding?.accentColor || '#005580';
  }

  get supportEmail(): string {
    return this.intent?.branding?.supportEmail || 'support@alltech.et';
  }

  get supportPhone(): string {
    return this.intent?.branding?.supportPhone || '+251 911 000000';
  }

  onLogoError(event: Event): void {
    const img = event.target as HTMLImageElement;
    if (img && img.src !== '/alltech-logo.svg') {
      img.src = '/alltech-logo.svg';
    }
  }

  reloadSession(): void {
    window.location.reload();
  }

  returnToMerchant(): void {
    if (this.intent?.returnUrl) {
      window.location.href = this.intent.returnUrl;
    } else if (window.history.length > 1) {
      window.history.back();
    } else {
      window.location.href = '/';
    }
  }

  openInNewTab(): void {
    window.open(window.location.href, '_blank');
  }

  private loadDemoFallback(): void {
    this.intent = {
      id: this.intentId || 'demo-order-1234',
      merchantId: 'm-001',
      orderReference: 'ORD-ET-2026-089',
      title: 'Addis Supermarket PLC',
      description: 'Annual Subscription & Gateway Services',
      amountMinorUnits: 25000,
      currency: 'ETB',
      preferredProvider: 'TELEBIRR',
      status: 1,
      returnUrl: '/success',
      branding: {
        businessName: 'Addis Supermarket PLC',
        logoUrl: '/alltech-logo.svg',
        primaryColor: '#0F5132',
        accentColor: '#198754',
        supportEmail: 'support@addissupermarket.et',
        supportPhone: '+251 911 223344',
        isVerified: true
      },
      createdAtUtc: new Date().toISOString(),
      expiresAtUtc: new Date(Date.now() + 1800000).toISOString()
    };
    this.isLoading = false;
  }
}

/** Parses an API timestamp as UTC even when the server omitted the trailing 'Z'/offset. */
function parseUtc(iso: string): number {
  const hasZone = /(Z|[+-]\d{2}:?\d{2})$/i.test(iso);
  return new Date(hasZone ? iso : iso + 'Z').getTime();
}
