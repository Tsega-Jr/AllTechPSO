import { Component, computed, effect, inject, signal } from '@angular/core';
import { CommonModule, DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';

import { ApiService } from '../../../core/services/api.service';
import { AuthService } from '../../../core/services/auth.service';
import { ModeService } from '../../../core/services/mode.service';
import {
  MerchantApiKeyDto,
  MerchantApiKeyItemDto
} from '../../../shared/models/merchant';

@Component({
  selector: 'app-api-keys',
  standalone: true,
  imports: [CommonModule, FormsModule, DatePipe],
  templateUrl: './api-keys.html',
  styleUrl: './api-keys.scss'
})
export class ApiKeys {
  private readonly modeService = inject(ModeService);
  private readonly apiService = inject(ApiService);
  private readonly auth = inject(AuthService);

  readonly canManageKeys = computed(() => this.auth.isDemo() || this.auth.isMerchantOwner() || (!this.auth.isMerchantSupport() && this.auth.hasPermission('merchant.apikeys.manage')));

  readonly isTestMode = this.modeService.isTestMode;
  protected readonly selectedEnvironment = computed<'Test' | 'Live'>(() => this.isTestMode() ? 'Test' : 'Live');

  readonly isSandbox = computed(() => this.selectedEnvironment() === 'Test');

  // Active key state (previous working logic before 38eef79)
  protected readonly keyData = signal<MerchantApiKeyDto | null>(null);
  protected readonly isLoading = signal<boolean>(true);

  readonly publicKey = computed(() => {
    const loaded = this.keyData();
    if (loaded?.publicKey) {
      return loaded.publicKey;
    }
    return this.isSandbox()
      ? 'pk_test_loading...'
      : 'pk_live_loading...';
  });

  readonly secretValue = computed(() => {
    const loaded = this.keyData();
    if (loaded?.secretKey) {
      return loaded.secretKey;
    }
    return this.isSandbox()
      ? 'sk_test_••••••••••••••••••••••••••••••••'
      : 'sk_live_••••••••••••••••••••••••••••••••';
  });

  protected readonly secretMasked = '••••••••••••••••••••••••••••••••••••••';

  /**
   * XPay keeps only a hash of the secret, so it is present only in the response that created or
   * rotated it. After that the page can show the masked key, never the secret.
   */
  readonly hasSecret = computed(() => !!this.keyData()?.secretKey);
  protected secretVisible = false;
  protected secretRotated = false;
  protected publicRotated = false;
  readonly isRotatingSecret = signal<boolean>(false);
  readonly isRotatingPublic = signal<boolean>(false);
  get isRegenerating() { return this.isRotatingSecret; }
  get secretRegenerated() { return this.secretRotated; }
  set secretRegenerated(val: boolean) { this.secretRotated = val; }

  // Copy feedback state
  protected readonly copiedPublic = signal<boolean>(false);
  protected readonly copiedSecret = signal<boolean>(false);
  protected readonly toastMessage = signal<string | null>(null);
  protected readonly toastIsError = signal<boolean>(false);
  private toastTimer: ReturnType<typeof setTimeout> | null = null;
  private copyPublicTimer: ReturnType<typeof setTimeout> | null = null;
  private copySecretTimer: ReturnType<typeof setTimeout> | null = null;

  // Task 4: List keys with last used
  protected readonly keys = signal<MerchantApiKeyItemDto[]>([]);
  protected readonly isLoadingKeys = signal<boolean>(true);
  protected readonly searchQuery = signal<string>('');
  protected readonly envFilter = signal<'ALL' | 'Live' | 'Test'>('ALL');

  // Task 3: Revoke key
  protected readonly isRevokeModalOpen = signal<boolean>(false);
  protected readonly keyToRevoke = signal<MerchantApiKeyItemDto | null>(null);
  protected revokeReason = '';
  protected readonly isRevoking = signal<boolean>(false);
  protected readonly keyActionConfirmation = signal<{
    type: 'secret' | 'public';
    environment: 'Test' | 'Live';
  } | null>(null);

  readonly filteredKeys = computed(() => {
    const q = this.searchQuery().trim().toLowerCase();
    const env = this.envFilter();

    return this.keys().filter(k => {
      const matchEnv = env === 'ALL' || k.environment.toUpperCase() === env.toUpperCase();
      const matchSearch = !q ||
        k.name.toLowerCase().includes(q) ||
        k.id.toLowerCase().includes(q) ||
        k.keyPrefix.toLowerCase().includes(q) ||
        k.secretKeyMasked.toLowerCase().includes(q) ||
        (k.publicKey && k.publicKey.toLowerCase().includes(q)) ||
        k.status.toLowerCase().includes(q);

      return matchEnv && matchSearch;
    });
  });

  constructor() {
    effect(() => {
      const mode = this.isTestMode() ? 'Test' : 'Live';
      this.loadActiveKey(mode);
      this.loadKeyList();
    });
  }

  loadActiveKey(environment: string): void {
    this.isLoading.set(true);
    this.keyData.set(null);
    this.secretRegenerated = false;
    this.secretVisible = false;

    this.apiService.get<MerchantApiKeyDto>('api-keys/me', { environment }).subscribe({
      next: (res) => {
        this.isLoading.set(false);
        if (res.data) {
          this.keyData.set(res.data);
        }
      },
      error: () => {
        this.isLoading.set(false);
      }
    });
  }

  loadKeyList(): void {
    this.isLoadingKeys.set(true);
    this.apiService.get<MerchantApiKeyItemDto[]>('api-keys/me/list').subscribe({
      next: (res) => {
        this.isLoadingKeys.set(false);
        if (res.data && Array.isArray(res.data)) {
          this.keys.set(res.data);
        }
      },
      error: () => {
        this.isLoadingKeys.set(false);
      }
    });
  }

  refreshAll(): void {
    const mode = this.selectedEnvironment();
    this.loadActiveKey(mode);
    this.loadKeyList();
  }

  toggleSecret(): void {
    this.secretVisible = !this.secretVisible;
  }

  get secretDisplay(): string {
    if (!this.hasSecret()) {
      return this.keyData()?.secretKeyMasked ?? this.secretMasked;
    }
    return this.secretVisible ? this.secretValue() : this.secretMasked;
  }

  copy(value: string, type: 'public' | 'secret' = 'public'): void {
    if (!value) {
      return;
    }

    const label = type === 'public' ? 'Public Key' : 'Secret Key';
    const onSuccess = () => {
      if (type === 'public') {
        this.copiedPublic.set(true);
        if (this.copyPublicTimer) clearTimeout(this.copyPublicTimer);
        this.copyPublicTimer = setTimeout(() => this.copiedPublic.set(false), 2000);
      } else {
        this.copiedSecret.set(true);
        if (this.copySecretTimer) clearTimeout(this.copySecretTimer);
        this.copySecretTimer = setTimeout(() => this.copiedSecret.set(false), 2000);
      }
      this.showToast(`${label} copied to clipboard`);
    };

    if (navigator.clipboard?.writeText) {
      navigator.clipboard.writeText(value).then(
        () => onSuccess(),
        () => this.fallbackCopy(value, onSuccess)
      );
    } else {
      this.fallbackCopy(value, onSuccess);
    }
  }

  private fallbackCopy(text: string, onSuccess: () => void): void {
    const el = document.createElement('textarea');
    el.value = text;
    el.style.position = 'fixed';
    el.style.left = '-9999px';
    document.body.appendChild(el);
    el.select();
    try {
      document.execCommand('copy');
      onSuccess();
    } catch {
      this.showToast('Unable to copy to clipboard.');
    } finally {
      document.body.removeChild(el);
    }
  }

  showToast(msg: string, isError = false): void {
    this.toastMessage.set(msg);
    this.toastIsError.set(isError);
    if (this.toastTimer) {
      clearTimeout(this.toastTimer);
    }
    this.toastTimer = setTimeout(() => {
      this.toastMessage.set(null);
    }, 3500);
  }

  // --- Public Key Regeneration Flow ---
  rotatePublicKey(): void {
    if (!this.canManageKeys() || this.isRotatingPublic()) {
      return;
    }

    this.keyActionConfirmation.set({ type: 'public', environment: this.selectedEnvironment() });
  }

  rotateSecret(): void {
    if (!this.canManageKeys() || this.isRotatingSecret()) {
      return;
    }

    this.keyActionConfirmation.set({ type: 'secret', environment: this.selectedEnvironment() });
  }

  closeKeyActionConfirmation(): void {
    this.keyActionConfirmation.set(null);
  }

  confirmKeyAction(): void {
    const action = this.keyActionConfirmation();
    if (!action || !this.canManageKeys()) {
      return;
    }

    this.keyActionConfirmation.set(null);
    if (action.type === 'public') {
      this.performPublicKeyRotation(action.environment);
    } else {
      this.performSecretRotation(action.environment);
    }
  }

  private performPublicKeyRotation(env: 'Test' | 'Live'): void {
    this.isRotatingPublic.set(true);

    this.apiService.post<MerchantApiKeyDto>('api-keys/me/regenerate-public', { environment: env, keyType: 'public' }).subscribe({
      next: (res) => {
        this.isRotatingPublic.set(false);
        if (res.data) {
          this.keyData.set(res.data);
          this.publicRotated = true;
          this.showToast('Public key regenerated successfully!', false);
        }
        this.loadKeyList();
      },
      error: (err) => {
        this.isRotatingPublic.set(false);
        this.showToast(`Failed to regenerate public key: ${ApiService.errorMessage(err)}`, true);
      }
    });
  }

  // --- Secret key rotation flow ---
  private performSecretRotation(env: 'Test' | 'Live'): void {
    this.isRotatingSecret.set(true);

    this.apiService.post<MerchantApiKeyDto>('api-keys/me/regenerate', { environment: env, keyType: 'secret' }).subscribe({
      next: (res) => {
        this.isRotatingSecret.set(false);
        if (res.data) {
          this.keyData.set(res.data);
          this.secretRotated = true;
          this.secretVisible = true;
          this.showToast('Secret key rotated successfully!', false);
        }
        this.loadKeyList();
      },
      error: (err) => {
        this.isRotatingSecret.set(false);
        this.showToast(`Failed to rotate secret key: ${ApiService.errorMessage(err)}`, true);
      }
    });
  }

  regenerateSecret(): void {
    this.rotateSecret();
  }

  // --- Task 3: Revoke Key Flow ---
  openRevokeModal(key: MerchantApiKeyItemDto): void {
    if (!this.canManageKeys()) {
      return;
    }
    this.keyToRevoke.set(key);
    this.revokeReason = '';
    this.isRevokeModalOpen.set(true);
  }

  closeRevokeModal(): void {
    this.isRevokeModalOpen.set(false);
    this.keyToRevoke.set(null);
  }

  submitRevokeKey(): void {
    const target = this.keyToRevoke();
    if (!target) return;

    this.isRevoking.set(true);
    this.apiService.post<MerchantApiKeyItemDto>(`api-keys/me/${target.id}/revoke`, {
      reason: this.revokeReason.trim() || 'Manual revocation via Merchant Portal'
    }).subscribe({
      next: () => {
        this.isRevoking.set(false);
        this.closeRevokeModal();
        const mode = this.selectedEnvironment();
        this.loadActiveKey(mode);
        this.loadKeyList();
        this.showToast('API key revoked successfully.', false);
      },
      error: (err) => {
        this.isRevoking.set(false);
        this.showToast(`Failed to revoke API key: ${ApiService.errorMessage(err)}`, true);
      }
    });
  }

  // Task 4: Format Last Used Relative Timestamp
  formatLastUsed(isoDate?: string | null): string {
    if (!isoDate) {
      return 'Never used';
    }
    try {
      const d = new Date(isoDate);
      const diffMs = Date.now() - d.getTime();
      const diffSec = Math.floor(diffMs / 1000);
      const diffMin = Math.floor(diffSec / 60);
      const diffHour = Math.floor(diffMin / 60);
      const diffDay = Math.floor(diffHour / 24);

      if (diffSec < 60) return 'Just now';
      if (diffMin < 60) return `${diffMin}m ago`;
      if (diffHour < 24) return `${diffHour}h ago`;
      if (diffDay < 7) return `${diffDay}d ago`;
      return d.toLocaleDateString([], { month: 'short', day: 'numeric', year: 'numeric' });
    } catch {
      return 'Never used';
    }
  }
}
