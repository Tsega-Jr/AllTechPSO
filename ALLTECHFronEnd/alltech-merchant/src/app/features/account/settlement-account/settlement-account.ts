import { Component, Input, OnInit, computed, inject, signal } from '@angular/core';
import { CommonModule, DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';

import { ApiService } from '../../../core/services/api.service';
import { AuthService } from '../../../core/services/auth.service';
import { SettlementStateService } from '../../../core/services/settlement-state.service';
import { ProviderIntegrationDto, SettlementAccountDto, UpsertSettlementAccountRequest } from '../../../shared/models/merchant';

@Component({
  selector: 'app-settlement-account',
  imports: [CommonModule, FormsModule, DatePipe, RouterLink],
  templateUrl: './settlement-account.html',
  styleUrl: './settlement-account.scss'
})
export class SettlementAccount implements OnInit {
  @Input() embedded = false;

  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly settlementState = inject(SettlementStateService);

  readonly canManageAccount = computed(() => this.auth.isDemo() || this.auth.isMerchantOwner() || (!this.auth.isMerchantSupport() && (this.auth.hasPermission('merchant.settlements.manage') || this.auth.hasPermission('merchant.settlement_account.manage'))));

  // Dynamic provider integrations fetched from /api/v1/admin/provider-integrations
  protected readonly providers = signal<ProviderIntegrationDto[]>([]);
  protected readonly loadingProviders = signal<boolean>(false);
  protected readonly activeProviders = computed(() =>
    this.providers().filter(p => p.status === 'Active' || p.status === 0 || String(p.status).toLowerCase() === 'active')
  );

  // Current fetched account state - synchronized with global SettlementStateService
  protected readonly account = this.settlementState.account;
  protected readonly loading = this.settlementState.loading;
  protected readonly saving = signal<boolean>(false);
  protected readonly isEditing = signal<boolean>(false);
  protected readonly showAccountNumber = signal<boolean>(false);
  protected readonly errorMessage = signal<string | null>(null);
  protected readonly successMessage = signal<string | null>(null);

  // Form model fields
  protected selectedProviderCode = '';
  protected accountNumber = '';
  protected accountHolderName = '';

  // Touched tracking
  protected providerTouched = false;
  protected accountNumberTouched = false;
  protected accountHolderTouched = false;

  ngOnInit(): void {
    this.loadProviders();

    const existing = this.account();
    if (existing) {
      this.populateForm(existing);
      this.isEditing.set(false);
    } else {
      this.load();
    }
  }

  loadProviders(): void {
    this.loadingProviders.set(true);
    this.api.get<ProviderIntegrationDto[]>('admin/provider-integrations').subscribe({
      next: (res) => {
        this.loadingProviders.set(false);
        const list = res.data ?? [];
        this.providers.set(list);

        // If an account exists, make sure form is populated with matched code
        const acc = this.account();
        if (acc) {
          this.populateForm(acc);
        }
      },
      error: () => {
        this.loadingProviders.set(false);
      }
    });
  }

  load(): void {
    this.errorMessage.set(null);

    this.settlementState.load(true).subscribe({
      next: (acc) => {
        if (acc) {
          this.populateForm(acc);
          this.isEditing.set(false);
        } else {
          this.selectedProviderCode = '';
          this.accountNumber = '';
          this.accountHolderName = '';
          this.isEditing.set(this.canManageAccount());
        }
      },
      error: (err) => {
        // 404 indicates no settlement account has been configured yet.
        if (err?.status === 404) {
          this.settlementState.setAccount(null);
          this.selectedProviderCode = '';
          this.accountNumber = '';
          this.accountHolderName = '';
          this.isEditing.set(this.canManageAccount());
        } else {
          this.errorMessage.set(ApiService.errorMessage(err));
        }
      }
    });
  }

  startEditing(): void {
    if (!this.canManageAccount()) return;
    const acc = this.account();
    if (acc) {
      this.populateForm(acc);
    }
    this.providerTouched = false;
    this.accountNumberTouched = false;
    this.accountHolderTouched = false;
    this.errorMessage.set(null);
    this.successMessage.set(null);
    this.isEditing.set(true);
  }

  cancelEditing(): void {
    const acc = this.account();
    if (acc) {
      this.populateForm(acc);
      this.isEditing.set(false);
    }
    this.providerTouched = false;
    this.accountNumberTouched = false;
    this.accountHolderTouched = false;
    this.errorMessage.set(null);
  }

  toggleShowAccountNumber(): void {
    this.showAccountNumber.update((v) => !v);
  }

  onProviderSelect(value: string): void {
    this.providerTouched = true;
    this.selectedProviderCode = value;
  }

  getProviderDisplayName(code?: string | null): string {
    if (!code) return '';
    const match = this.providers().find(p => p.providerCode.toLowerCase() === code.toLowerCase());
    return match ? match.displayName : (this.account()?.providerName || this.account()?.bankName || code);
  }

  get selectedProviderDisplayName(): string {
    return this.getProviderDisplayName(this.selectedProviderCode);
  }

  onAccountNumberInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    // Account number must only accept digits and spaces (no alphabets or special characters)
    const cleaned = input.value.replace(/[^0-9 ]/g, '');
    if (input.value !== cleaned) {
      input.value = cleaned;
    }
    this.accountNumber = cleaned;
  }

  onAccountNumberBlur(): void {
    this.accountNumberTouched = true;
  }

  onAccountHolderInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    // Account holder name only accepts alphabets and characters (spaces, punctuation), not numbers
    const cleaned = input.value.replace(/[0-9]/g, '');
    if (input.value !== cleaned) {
      input.value = cleaned;
    }
    this.accountHolderName = cleaned;
  }

  onAccountHolderBlur(): void {
    this.accountHolderTouched = true;
  }

  get providerError(): string | null {
    if (!this.providerTouched) return null;
    if (!this.activeProviders().some(provider => provider.providerCode === this.selectedProviderCode.trim())) {
      return 'Please select an available commercial bank or provider.';
    }
    return null;
  }

  get accountNumberError(): string | null {
    if (!this.accountNumberTouched) return null;
    const val = this.accountNumber?.trim() || '';
    if (!val) {
      return 'Bank account number is required.';
    }
    if (!/^[0-9 ]+$/.test(val)) {
      return 'Bank account number may only contain digits and spaces.';
    }
    const cleanDigits = val.replace(/\s+/g, '');
    if (cleanDigits.length < 4 || cleanDigits.length > 34) {
      return 'Bank account number must be between 4 and 34 characters.';
    }
    return null;
  }

  get accountHolderError(): string | null {
    if (!this.accountHolderTouched) return null;
    const val = this.accountHolderName?.trim() || '';
    if (!val) {
      return 'Account holder name is required.';
    }
    if (/\d/.test(val)) {
      return 'Account holder name cannot contain numbers (letters and characters only).';
    }
    if (val.length < 2) {
      return 'Account holder name must be at least 2 characters.';
    }
    if (val.length > 200) {
      return 'Account holder name cannot exceed 200 characters.';
    }
    return null;
  }

  get canSave(): boolean {
    const providerValid = this.activeProviders().some(provider => provider.providerCode === this.selectedProviderCode.trim());
    const num = this.accountNumber?.trim() || '';
    const numValid = num.length >= 4 && num.length <= 34 && /^[0-9 ]+$/.test(num);
    const holder = this.accountHolderName?.trim() || '';
    const holderValid = holder.length >= 2 && holder.length <= 200 && !/\d/.test(holder);
    return providerValid && numValid && holderValid && !this.saving();
  }

  get maskedAccountNumber(): string {
    const num = this.account()?.accountNumber || '';
    if (!num) return '';
    if (this.showAccountNumber()) return num;

    const clean = num.replace(/\s+/g, '');
    if (clean.length <= 4) return num;
    const lastFour = clean.slice(-4);
    const maskedLength = clean.length - 4;
    const maskedGroups = '•••• '.repeat(Math.ceil(maskedLength / 4)).trim();
    return `${maskedGroups} ${lastFour}`;
  }

  save(): void {
    if (!this.canManageAccount()) return;
    this.providerTouched = true;
    this.accountNumberTouched = true;
    this.accountHolderTouched = true;

    if (!this.canSave) {
      if (this.providerError) {
        this.errorMessage.set(this.providerError);
      } else if (this.accountNumberError) {
        this.errorMessage.set(this.accountNumberError);
      } else if (this.accountHolderError) {
        this.errorMessage.set(this.accountHolderError);
      }
      return;
    }

    const payload: UpsertSettlementAccountRequest = {
      providerCode: this.selectedProviderCode.trim(),
      accountNumber: this.accountNumber.trim(),
      accountHolderName: this.accountHolderName.trim(),
      bankName: this.selectedProviderDisplayName
    };

    this.saving.set(true);
    this.errorMessage.set(null);
    this.successMessage.set(null);

    this.api.put<SettlementAccountDto>('merchants/me/settlement-account/update', payload).subscribe({
      next: (res) => {
        this.saving.set(false);
        if (res.data) {
          this.applyAccount(res.data);
        }
        this.isEditing.set(false);
        this.successMessage.set('Settlement bank account saved successfully. Automated disbursements will be directed to this bank account.');
      },
      error: (err) => {
        this.saving.set(false);
        this.errorMessage.set(ApiService.errorMessage(err));
      }
    });
  }

  private applyAccount(account: SettlementAccountDto): void {
    this.settlementState.setAccount(account);
    this.populateForm(account);
  }

  private populateForm(account: SettlementAccountDto): void {
    this.selectedProviderCode = account.providerCode || account.bankName || '';
    this.accountNumber = account.accountNumber;
    this.accountHolderName = account.accountHolderName;
  }
}
