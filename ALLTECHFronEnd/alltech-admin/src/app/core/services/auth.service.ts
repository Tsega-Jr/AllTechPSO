import { Injectable, computed, inject, signal } from '@angular/core';
import { Observable, map, of, switchMap } from 'rxjs';

import { ApiService } from './api.service';
import { ApiResponse } from '../../shared/models/api-response';
import { AuthSession } from '../../shared/models/identity';

/** The login endpoint either returns a token or asks for the second factor. */
interface LoginEnvelope extends ApiResponse<string> {
  mfaRequired?: boolean;
  mfaToken?: string;
  expiresInSeconds?: number;
}

export type LoginOutcome =
  | { kind: 'session'; session: AuthSession }
  | { kind: 'mfa'; mfaToken: string; expiresInSeconds: number };

interface MeResponse {
  accessToken: string;
  user: AuthSession['user'];
  roles: string[];
  permissions: string[];
  mfaSetupRequired?: boolean;
}

const SESSION_KEY = 'xpay_admin_session';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly api = inject(ApiService);

  private readonly session = signal<AuthSession | null>(this.load());

  readonly currentSession = this.session.asReadonly();
  readonly isAuthenticated = computed(() => this.session() !== null);
  readonly user = computed(() => this.session()?.user ?? null);
  readonly permissions = computed(() => this.session()?.permissions ?? []);
  readonly roles = computed(() => this.session()?.roles ?? []);
  readonly mfaSetupRequired = computed(() => this.session()?.mfaSetupRequired === true);

  hasPermission(code: string): boolean {
    return this.permissions().includes(code);
  }

  /** True when the stored access token has passed its absolute JWT lifetime. */
  isExpired(): boolean {
    const session = this.session();
    if (!session?.expiresAt) {
      return false;
    }
    return Date.now() >= session.expiresAt;
  }

  login(username: string, password: string): Observable<LoginOutcome> {
    const encode = (value: string) => btoa(unescape(encodeURIComponent(value)));
    return (this.api.post<string>('auth/login', {
      username: encode(username),
      password: encode(password),
      t: Date.now()
    }) as Observable<LoginEnvelope>).pipe(
      switchMap((response): Observable<LoginOutcome> => {
        if (response.mfaRequired && response.mfaToken) {
          return of({ kind: 'mfa', mfaToken: response.mfaToken, expiresInSeconds: response.expiresInSeconds ?? 300 });
        }
        return this.startSession(response.data).pipe(map((session) => ({ kind: 'session', session })));
      })
    );
  }

  /** Second login step: an authenticator code or a recovery code. */
  verifyMfa(mfaToken: string, code: string): Observable<AuthSession> {
    return this.api.post<string>('auth/mfa/verify', { mfaToken, code }).pipe(
      switchMap((response) => this.startSession(response.data))
    );
  }

  /** Reloads the profile and a fresh token (e.g. after turning MFA on, which lifts the setup requirement). */
  refreshSession(): Observable<AuthSession> {
    return this.api.get<MeResponse>('auth/me').pipe(map((me) => this.applyMe(me.data)));
  }

  private startSession(token: string | null): Observable<AuthSession> {
    if (!token) {
      throw new Error('Login response was empty.');
    }
    this.set({
      accessToken: token,
      user: null as unknown as AuthSession['user'],
      roles: [],
      permissions: [],
      demo: false,
      expiresAt: this.decodeExpiry(token)
    });
    return this.api.get<MeResponse>('auth/me').pipe(map((me) => this.applyMe(me.data)));
  }

  private applyMe(payload: MeResponse | null): AuthSession {
    if (!payload) {
      throw new Error('Profile load failed.');
    }
    const session: AuthSession = {
      accessToken: payload.accessToken,
      user: payload.user,
      roles: payload.roles,
      permissions: payload.permissions,
      demo: false,
      expiresAt: this.decodeExpiry(payload.accessToken),
      mfaSetupRequired: payload.mfaSetupRequired === true
    };
    this.set(session);
    return session;
  }

  logout(): void {
    this.session.set(null);
    sessionStorage.removeItem(SESSION_KEY);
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
    sessionStorage.setItem(SESSION_KEY, JSON.stringify(next));
  }

  private load(): AuthSession | null {
    try {
      const raw = sessionStorage.getItem(SESSION_KEY);
      if (!raw) {
        return null;
      }
      const parsed = JSON.parse(raw) as AuthSession;
      if (parsed.demo === true) {
        sessionStorage.removeItem(SESSION_KEY);
        return null;
      }
      return parsed;
    } catch {
      return null;
    }
  }
}