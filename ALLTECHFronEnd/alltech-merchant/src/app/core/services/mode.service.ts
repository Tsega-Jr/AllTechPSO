import { Injectable, computed, effect, inject, signal } from '@angular/core';
import { NavigationEnd, Router } from '@angular/router';
import { AuthService } from './auth.service';
import { ApiService } from './api.service';
import { catchError, filter, finalize, of, timeout } from 'rxjs';

export type PortalMode = 'live' | 'test';
const STORAGE_KEY = 'xpay_portal_mode';

@Injectable({ providedIn: 'root' })
export class ModeService {
  private readonly auth = inject(AuthService);
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  private readonly eligibilityLoaded = signal(false);
  private readonly liveModeEligible = signal(false);
  private refreshInProgress = false;
  private monitoringStarted = false;
  private wasAuthenticated = false;

  readonly canAccessLiveMode = computed(() => {
    return this.auth.isAuthenticated() && !this.auth.isDemo() &&
      this.eligibilityLoaded() && this.liveModeEligible();
  });

  private readonly currentMode = signal<PortalMode>('test');

  readonly mode = this.currentMode.asReadonly();
  readonly isTestMode = computed(() => this.currentMode() === 'test');
  readonly isLiveMode = computed(() => this.currentMode() === 'live');

  constructor() {
    // ModeService can be instantiated by the HTTP interceptor during the
    // unauthenticated login request. React to session changes so eligibility
    // checking starts as soon as login establishes a real merchant session.
    effect(() => {
      if (this.auth.isAuthenticated() && !this.auth.isDemo()) {
        if (!this.wasAuthenticated) {
          this.wasAuthenticated = true;
          this.startEligibilityMonitoring();
        }
        return;
      }

      this.wasAuthenticated = false;
      this.liveModeEligible.set(false);
      this.eligibilityLoaded.set(true);
      if (this.currentMode() === 'live') {
        this.currentMode.set('test');
        this.setStoredMode('test');
      }
    });

    // Reactive safeguard: if live mode is not allowed for this merchant, force test/demo mode
    effect(() => {
      const allowed = this.canAccessLiveMode();
      if (!allowed && this.currentMode() === 'live') {
        this.currentMode.set('test');
        this.setStoredMode('test');
      }
    });
  }

  toggleMode(): void {
    if (this.isTestMode() && !this.canAccessLiveMode()) {
      return; // Block toggling to live mode when not approved
    }
    const nextMode: PortalMode = this.isTestMode() ? 'live' : 'test';
    this.setMode(nextMode);
  }

  setMode(target: PortalMode): void {
    if (target === 'live' && !this.canAccessLiveMode()) {
      return; // Guard: Live mode strictly forbidden until merchant is approved
    }

    this.currentMode.set(target);
    this.setStoredMode(target);
  }

  private refreshEligibility(restoreSavedMode = false): void {
    if (this.refreshInProgress || !this.auth.isAuthenticated() || this.auth.isDemo()) return;
    this.refreshInProgress = true;

    this.api.get<boolean>('merchants/me/live-mode-eligibility').pipe(
      timeout(10000),
      catchError(() => of(null)),
      finalize(() => this.refreshInProgress = false)
    ).subscribe((eligibility) => {
      this.liveModeEligible.set(eligibility?.data === true);
      this.eligibilityLoaded.set(true);

      if (restoreSavedMode && this.canAccessLiveMode() && this.readStoredMode() === 'live') {
        this.currentMode.set('live');
      }
    });
  }

  private startEligibilityMonitoring(): void {
    this.eligibilityLoaded.set(false);
    this.refreshEligibility(true);

    if (!this.monitoringStarted && typeof window !== 'undefined') {
      this.monitoringStarted = true;
      window.addEventListener('xpay:merchant_updated', () => this.refreshEligibility());
      this.router.events.pipe(
        filter((event): event is NavigationEnd => event instanceof NavigationEnd)
      ).subscribe(() => this.refreshEligibility());
    }
  }

  /**
   * Resolves a navigation path. Returns normal path without prefix.
   */
  resolvePath(path: string): string {
    const cleanPath = path.startsWith('/') ? path : `/${path}`;
    return cleanPath.replace(/^\/test(\/|$)/, '/');
  }

  private readStoredMode(): PortalMode {
    if (typeof window !== 'undefined') {
      try {
        return localStorage.getItem(STORAGE_KEY) === 'live' ? 'live' : 'test';
      } catch {}
    }
    return 'test';
  }

  private setStoredMode(m: PortalMode): void {
    if (typeof window !== 'undefined') {
      try {
        localStorage.setItem(STORAGE_KEY, m);
      } catch {}
    }
  }
}
