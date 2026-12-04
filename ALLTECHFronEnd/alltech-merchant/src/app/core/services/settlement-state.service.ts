import { Injectable, computed, inject, signal } from '@angular/core';
import { Observable, map, catchError, of, shareReplay } from 'rxjs';

import { ApiService } from './api.service';
import { AuthService } from './auth.service';
import { SettlementAccountDto } from '../../shared/models/merchant';

const SETTLEMENT_ACCOUNT_STORAGE_KEY = 'xpay_settlement_account_cache';

@Injectable({ providedIn: 'root' })
export class SettlementStateService {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);

  private cacheUserId = this.auth.user()?.id ?? null;
  private userGeneration = 0;
  private readonly accountSignal = signal<SettlementAccountDto | null>(this.loadCache());
  private readonly loadingSignal = signal<boolean>(!this.accountSignal());

  readonly account = computed(() =>
    this.cacheUserId === (this.auth.user()?.id ?? null) ? this.accountSignal() : null
  );
  readonly loading = this.loadingSignal.asReadonly();

  private inFlight$: Observable<SettlementAccountDto | null> | null = null;
  private fetchedAt = 0;

  /** True when a real fetch populated the shared state within `maxAgeMs`. */
  isFresh(maxAgeMs = 5000): boolean {
    return this.accountSignal() !== null && Date.now() - this.fetchedAt < maxAgeMs;
  }

  /**
   * Loads the settlement bank account. If cached data exists, it provides it
   * synchronously (0ms) and refreshes in the background for real-time accuracy.
   */
  load(force = false): Observable<SettlementAccountDto | null> {
    this.syncUser();
    const cached = this.accountSignal();

    if (!force && cached) {
      this.loadingSignal.set(false);
      return of(cached);
    }

    if (this.inFlight$) {
      return this.inFlight$;
    }

    this.loadingSignal.set(true);

    const requestGeneration = this.userGeneration;
    this.inFlight$ = this.api.get<SettlementAccountDto>('merchants/me/settlement-account/get').pipe(
      map((res) => {
        if (requestGeneration !== this.userGeneration) return null;
        const next = res.data ?? null;
        this.fetchedAt = Date.now();
        this.setAccount(next);
        this.loadingSignal.set(false);
        this.inFlight$ = null;
        return next;
      }),
      catchError(() => {
        if (requestGeneration !== this.userGeneration) {
          return of(this.account());
        }
        this.loadingSignal.set(false);
        this.inFlight$ = null;
        return of(this.account());
      }),
      shareReplay(1)
    );

    return this.inFlight$;
  }

  /**
   * Broadcasts account updates in real time to all subscribing views.
   */
  setAccount(account: SettlementAccountDto | null): void {
    this.syncUser();
    this.accountSignal.set(account);
    this.saveCache(account);
  }

  private loadCache(): SettlementAccountDto | null {
    const storageKey = this.storageKey;
    if (!storageKey) return null;

    try {
      const raw = sessionStorage.getItem(storageKey) || localStorage.getItem(storageKey);
      return raw ? (JSON.parse(raw) as SettlementAccountDto) : null;
    } catch {
      return null;
    }
  }

  private saveCache(account: SettlementAccountDto | null): void {
    const storageKey = this.storageKey;
    if (!storageKey) return;

    try {
      if (account) {
        const json = JSON.stringify(account);
        sessionStorage.setItem(storageKey, json);
        localStorage.setItem(storageKey, json);
      } else {
        sessionStorage.removeItem(storageKey);
        localStorage.removeItem(storageKey);
      }
    } catch {
      // Ignore storage errors
    }
  }

  private get storageKey(): string | null {
    const userId = this.auth.user()?.id;
    return userId ? `${SETTLEMENT_ACCOUNT_STORAGE_KEY}:${userId}` : null;
  }

  private syncUser(): void {
    const userId = this.auth.user()?.id ?? null;
    if (userId === this.cacheUserId) return;

    this.cacheUserId = userId;
    this.userGeneration++;
    this.inFlight$ = null;
    this.accountSignal.set(this.loadCache());
    this.loadingSignal.set(!this.accountSignal());
    this.fetchedAt = 0;
  }
}
