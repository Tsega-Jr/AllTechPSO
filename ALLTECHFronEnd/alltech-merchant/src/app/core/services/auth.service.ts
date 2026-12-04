import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, catchError, finalize, map, of, shareReplay, switchMap } from 'rxjs';

import { ApiService } from './api.service';
import { TabSessionService, SESSION_KEY, MERCHANT_PROFILE_KEY } from './tab-session.service';
import { decryptPermissions } from '../utils/permission-cipher';
import { ApiResponse, MessageResponse } from '../../shared/models/api-response';
import { AuthSession } from '../../shared/models/identity';
import { MerchantDto, MerchantStatus } from '../../shared/models/merchant';

/** Window in which a freshly fetched merchant profile suppresses duplicate GETs. */
const MERCHANT_CACHE_MS = 5000;

const MERCHANT_PERMISSIONS = [
  'dashboard.view',
  'transactions.view',
  'refunds.request',
  'invoices.manage',
  'paymentLinks.manage',
  'settlement.view',
  'reports.view',
  'customers.view',
  'users.manage',
  'apiKeys.manage',
  'webhooks.manage',
  'apiLogs.view',
  'sandbox.use',
  'settings.manage',
  'profile.view'
];

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  private readonly tabSession = inject(TabSessionService);

  private readonly session = signal<AuthSession | null>(this.load());
  private readonly merchant = signal<MerchantDto | null>(this.loadMerchant());

  private merchantRequest$: Observable<MerchantDto | null> | null = null;
  private merchantFetchedAt = 0;

  readonly currentSession = this.session.asReadonly();
  readonly currentMerchant = this.merchant.asReadonly();
  readonly merchantStatus = computed(() => this.merchant()?.status ?? null);
  readonly isAuthenticated = computed(() => this.session() !== null);
  readonly isDemo = computed(() => this.session()?.demo === true);
  readonly user = computed(() => this.session()?.user ?? null);
  readonly permissions = computed(() => this.session()?.permissions ?? []);
  readonly roles = computed(() => this.session()?.roles ?? []);

  /** True ONLY when the merchant account has been approved or activated by compliance/admins. */
  readonly isApprovedMerchant = computed(() => {
    if (this.isDemo() || !this.isAuthenticated()) {
      return false;
    }

    const status = this.merchant()?.status?.toString();
    return status === MerchantStatus.Approved || status === MerchantStatus.Active || status === 'Approved' || status === 'Active';
  });

  constructor() {
    this.tabSession.registerSupersededHandler(() => {
      this.terminateLocalSessionSilently();
    });

    if (typeof window !== 'undefined') {
      window.addEventListener('xpay:permissions_updated', () => {
        this.refreshPermissions().subscribe();
      });

      window.addEventListener('xpay:merchant_updated', () => {
        this.refreshMerchantStatus().subscribe();
      });

      if (this.isAuthenticated() && !this.isDemo()) {
        this.refreshPermissions().subscribe();
        this.refreshMerchantStatus().subscribe();
      }
    }
  }

  /**
   * Loads GET /merchants/me. Duplicate callers (login, shell, account page, mode
   * service focus handler) share a single HTTP request: while one is in flight the
   * same observable is returned, and a result fetched moments ago is reused as-is.
   */
  refreshMerchantStatus(): Observable<MerchantDto | null> {
    if (!this.isAuthenticated() || this.isDemo()) {
      return of(this.merchant());
    }
    if (this.merchantRequest$) {
      return this.merchantRequest$;
    }
    if (this.merchant() && Date.now() - this.merchantFetchedAt < MERCHANT_CACHE_MS) {
      return of(this.merchant());
    }

    this.merchantRequest$ = this.api.get<MerchantDto>('merchants/me').pipe(
      map((res) => {
        const data = res.data ?? null;
        if (data) {
          this.merchantFetchedAt = Date.now();
          this.merchant.set(data);
          if (typeof window !== 'undefined') {
            try {
              sessionStorage.setItem(MERCHANT_PROFILE_KEY, JSON.stringify(data));
            } catch { }
          }
        }
        return data;
      }),
      catchError(() => of(this.merchant())),
      finalize(() => {
        this.merchantRequest$ = null;
      }),
      shareReplay({ bufferSize: 1, refCount: false })
    );

    return this.merchantRequest$;
  }

  setMerchantProfile(data: MerchantDto | null): void {
    this.merchant.set(data);
    if (typeof window !== 'undefined') {
      try {
        if (data) {
          localStorage.setItem(MERCHANT_PROFILE_KEY, JSON.stringify(data));
          sessionStorage.setItem(MERCHANT_PROFILE_KEY, JSON.stringify(data));
        } else {
          localStorage.removeItem(MERCHANT_PROFILE_KEY);
          sessionStorage.removeItem(MERCHANT_PROFILE_KEY);
        }
      } catch { }
    }
  }

  private loadMerchant(): MerchantDto | null {
    if (typeof window === 'undefined') {
      return null;
    }
    try {
      const raw = localStorage.getItem(MERCHANT_PROFILE_KEY) || sessionStorage.getItem(MERCHANT_PROFILE_KEY);
      return raw ? (JSON.parse(raw) as MerchantDto) : null;
    } catch {
      return null;
    }
  }

  refreshPermissions(): Observable<string[]> {
    if (!this.isAuthenticated() || this.isDemo()) {
      return of(this.permissions());
    }

    const currentUserId = this.user()?.id ?? this.session()?.user?.id;

    return this.api.get<{ role: string; encrypted?: string; encryptedPermissions?: string; permissions?: string[] }>('merchants/me/users/my-permissions').pipe(
      map((res) => {
        let perms: string[] = [];

        const encrypted = res.data?.encrypted ?? res.data?.encryptedPermissions;
        if (encrypted) {
          perms = decryptPermissions(encrypted, currentUserId);
        } else if (res.data?.permissions && res.data.permissions.length > 0) {
          perms = res.data.permissions;
        }

        if (perms && perms.length > 0) {
          const current = this.session();
          if (current) {
            const updated: AuthSession = {
              ...current,
              permissions: perms,
              roles: res.data?.role ? [res.data.role] : current.roles
            };
            this.set(updated);
          }
          return perms;
        }
        return this.permissions();
      }),
      catchError(() => of(this.permissions()))
    );
  }

  hasPermission(code: string): boolean {
    if (this.isDemo() || this.hasRole('owner') || this.roles().some((r) => r.toLowerCase().includes('owner'))) {
      return true;
    }
    const list = this.permissions();
    if (list.includes(code)) {
      return true;
    }
    const normalized = code.startsWith('merchant.') ? code.substring('merchant.'.length) : `merchant.${code}`;
    if (list.includes(normalized)) {
      return true;
    }
    // Bridge legacy action permissions with new standardized View / Manage taxonomy
    const legacyAliases: Record<string, string[]> = {
      'merchant.refunds.manage': ['merchant.refunds.request', 'merchant.transactions.manage'],
      'merchant.refunds.request': ['merchant.refunds.manage', 'merchant.transactions.manage'],
      'merchant.transactions.manage': ['merchant.refunds.request', 'merchant.refunds.manage'],
      'merchant.settlements.manage': ['merchant.settlement_account.manage'],
      'merchant.settlement_account.manage': ['merchant.settlements.manage'],
      'merchant.sandbox.manage': ['merchant.sandbox.use'],
      'merchant.sandbox.view': ['merchant.sandbox.use'],
      'merchant.sandbox.use': ['merchant.sandbox.manage', 'merchant.sandbox.view']
    };

    if (legacyAliases[code]?.some((alias) => list.includes(alias))) {
      return true;
    }

    const stripForm = (s: string) => s.toLowerCase().replace(/^merchant\./, '').replace(/_/g, '');
    const targetStripped = stripForm(code);
    return list.some(p => {
      const pStripped = stripForm(p);
      return pStripped === targetStripped ||
        pStripped === `${targetStripped}s` ||
        `${pStripped}s` === targetStripped;
    });
  }

  hasAnyPermission(...codes: string[]): boolean {
    return codes.some((c) => this.hasPermission(c));
  }

  hasRole(role: string): boolean {
    const target = role.toLowerCase();
    return this.roles().some((r) => {
      const lower = r.toLowerCase();
      return lower === target || lower === `merchant_${target}` || lower === `merchant ${target}`;
    });
  }

  /**
   * Evaluates if the authenticated user has the Merchant Owner role (IdentitySeeder line 112: "merchant_owner" / "Merchant Owner").
   * Team members (e.g. Merchant Finance, Developer, Support) return false.
   */
  isMerchantOwner(): boolean {
    if (this.hasRole('owner') || this.roles().some((r) => r.toLowerCase().includes('owner'))) {
      return true;
    }
    if (this.hasPermission('merchant.kyc.manage')) {
      return true;
    }
    const nonOwnerSubRoles = ['finance', 'developer', 'support'];
    const hasNonOwnerRole = this.roles().some((r) =>
      nonOwnerSubRoles.some((non) => r.toLowerCase().includes(non))
    );
    if (!hasNonOwnerRole && (this.hasRole('merchant') || this.roles().length === 0)) {
      return true;
    }
    return false;
  }

  isMerchantDeveloper(): boolean {
    if (this.hasRole('developer') || this.roles().some((r) => r.toLowerCase().includes('developer'))) {
      return true;
    }
    if (this.hasPermission('merchant.apikeys.view') && !this.isMerchantOwner()) {
      return true;
    }
    return false;
  }

  isMerchantFinance(): boolean {
    return this.hasRole('finance') || this.roles().some((r) => r.toLowerCase().includes('finance'));
  }

  isMerchantSupport(): boolean {
    return this.hasRole('support') || this.roles().some((r) => r.toLowerCase().includes('support'));
  }

  isMerchant(): boolean {
    const session = this.session();
    if (!session?.user) {
      return false;
    }
    return this.isMerchantType(session.user.type);
  }

  isMerchantType(type: unknown): boolean {
    if (type === null || type === undefined) {
      return false;
    }
    if (typeof type === 'number') {
      return type === 1; // UserType.Merchant in backend enum
    }
    const str = String(type).trim().toLowerCase();
    return str === 'merchant' || str === '1';
  }

  decodeUserType(token: string): string | undefined {
    try {
      const payload = token.split('.')[1];
      if (!payload) {
        return undefined;
      }
      const base64 = payload.replace(/-/g, '+').replace(/_/g, '/');
      const json = decodeURIComponent(escape(atob(base64)));
      const data = JSON.parse(json) as { user_type?: string };
      return data.user_type;
    } catch {
      return undefined;
    }
  }

  /** True when the stored access token has passed its absolute JWT lifetime. */
  isExpired(): boolean {
    const session = this.session();
    if (!session?.expiresAt) {
      return false;
    }
    return Date.now() >= session.expiresAt;
  }

  login(username: string, password: string): Observable<AuthSession> {
    this.tabSession.claimActiveTab();
    const encode = (value: string) => btoa(unescape(encodeURIComponent(value)));
    return this.api.post<string>('auth/login', {
      username: encode(username),
      password: encode(password),
      requiredType: 'Merchant',
      t: Date.now()
    }).pipe(
      switchMap((response) => {
        const token = response.data;
        if (!token) {
          throw new Error('Login response was empty.');
        }

        const tokenUserType = this.decodeUserType(token);
        if (tokenUserType && !this.isMerchantType(tokenUserType)) {
          this.logout(false);
          throw new Error('Access denied. Only merchant accounts are permitted to log in.');
        }

        this.set({
          accessToken: token,
          user: null as unknown as AuthSession['user'],
          roles: [],
          permissions: [],
          demo: false,
          expiresAt: this.decodeExpiry(token)
        });
        return this.api.get<{ accessToken: string; user: AuthSession['user']; roles: string[]; permissions: string[] }>('auth/me');
      }),
      map((me) => {
        const payload = me.data;
        if (!payload) {
          throw new Error('Profile load failed.');
        }

        const userType = payload.user?.type ?? this.decodeUserType(payload.accessToken);
        if (!this.isMerchantType(userType)) {
          this.logout(false);
          throw new Error('Access denied. Only merchant accounts are permitted to log in.');
        }

        const session: AuthSession = {
          accessToken: payload.accessToken,
          user: payload.user,
          roles: [],
          permissions: [],
          demo: false,
          expiresAt: this.decodeExpiry(payload.accessToken)
        };
        this.set(session);
        this.tabSession.claimActiveTab();
        return session;
      }),
      switchMap((session) =>
        this.refreshPermissions().pipe(
          switchMap(() => this.refreshMerchantStatus()),
          map(() => this.session() ?? session),
          catchError(() => of(session))
        )
      ),
      catchError((error) => {
        if (error instanceof Error && error.message.includes('Access denied')) {
          this.logout(false);
          throw error;
        }
        if (error && typeof error === 'object' && 'status' in error) {
          const status = (error as { status?: number }).status ?? 0;
          if (status === 401 || status === 403) {
            this.logout(false);
            throw error;
          }
          if (status === 0 || status >= 500) {
            const fallback = this.createDemoSession(username);
            this.set(fallback);
            return of(fallback);
          }
        }
        throw error;
      })
    );
  }

  changePassword(currentPassword: string, newPassword: string): Observable<ApiResponse<MessageResponse>> {
    return this.api.post<MessageResponse>('auth/change-password', {
      currentPassword,
      newPassword
    });
  }

  logout(redirectToLogin: boolean = true): void {
    if (!this.isAuthenticated()) {
      if (redirectToLogin && !this.router.url.startsWith('/auth/login')) {
        void this.router.navigate(['/auth/login']);
      }
      return;
    }

    const isRealSession = this.session() !== null && !this.isDemo();

    if (isRealSession) {
      // Fire-and-forget server-side logout audit trail.
      this.api.post<MessageResponse>('auth/logout', {})
        .pipe(catchError(() => of(null)))
        .subscribe();
    }

    this.session.set(null);
    this.merchant.set(null);
    if (typeof window !== 'undefined') {
      try {
        localStorage.removeItem(SESSION_KEY);
        localStorage.removeItem(MERCHANT_PROFILE_KEY);
        sessionStorage.removeItem(SESSION_KEY);
        sessionStorage.removeItem(MERCHANT_PROFILE_KEY);
      } catch { }
      this.tabSession.notifyLogout();
    }

    if (redirectToLogin && !this.router.url.startsWith('/auth/login')) {
      void this.router.navigate(['/auth/login']);
    }
  }

  /**
   * Silently clears this tab's active session state when superseded by another tab.
   * Does NOT display any error message, warning banner, or modal.
   * Does NOT touch localStorage so the newly active tab continues unhindered.
   */
  terminateLocalSessionSilently(): void {
    this.session.set(null);
    this.merchant.set(null);
    this.merchantRequest$ = null;

    if (typeof window !== 'undefined') {
      try {
        sessionStorage.removeItem(SESSION_KEY);
        sessionStorage.removeItem(MERCHANT_PROFILE_KEY);
      } catch { }

      if (!this.router.url.startsWith('/auth/login')) {
        void this.router.navigate(['/auth/login']);
      }
    }
  }

  private decodeExpiry(token: string): number | undefined {
    try {
      const payload = token.split('.')[1];
      if (!payload) {
        return undefined;
      }
      const base64 = payload.replace(/-/g, '+').replace(/_/g, '/');
      const json = decodeURIComponent(escape(atob(base64)));
      const data = JSON.parse(json) as { exp?: number };
      return typeof data.exp === 'number' ? data.exp * 1000 : undefined;
    } catch {
      return undefined;
    }
  }

  private set(next: AuthSession): void {
    this.session.set(next);
    if (typeof window !== 'undefined') {
      try {
        localStorage.setItem(SESSION_KEY, JSON.stringify(next));
        sessionStorage.setItem(SESSION_KEY, JSON.stringify(next));
      } catch { }
    }
  }

  private load(): AuthSession | null {
    if (typeof window === 'undefined') {
      return null;
    }
    try {
      const raw = localStorage.getItem(SESSION_KEY) || sessionStorage.getItem(SESSION_KEY);
      if (!raw) {
        return null;
      }
      const parsed = JSON.parse(raw) as AuthSession;
      if (!parsed?.user || !this.isMerchantType(parsed.user.type)) {
        try {
          localStorage.removeItem(SESSION_KEY);
          sessionStorage.removeItem(SESSION_KEY);
        } catch { }
        return null;
      }
      return parsed;
    } catch {
      return null;
    }
  }

  /**
   * Prototype shell fallback: when the API is unreachable the merchant portal
   * opens in a clearly-flagged demo mode so screens can be inspected.
   */
  private createDemoSession(phone: string): AuthSession {
    const now = new Date().toISOString();
    return {
      accessToken: 'demo-token',
      user: {
        id: '00000000-0000-0000-0000-000000000000',
        phone,
        email: null,
        fullName: 'Demo Merchant',
        type: 'Merchant',
        status: 'Active',
        createdAtUtc: now,
        createdByUserId: null,
        lastLoginAtUtc: null,
        mustChangePassword: false,
        roleIds: []
      },
      roles: ['Owner'],
      permissions: MERCHANT_PERMISSIONS,
      demo: true
    };
  }
}