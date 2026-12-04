import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { EMPTY, catchError, throwError } from 'rxjs';

import { AuthService } from '../services/auth.service';
import { ModeService } from '../services/mode.service';
import { TabSessionService } from '../services/tab-session.service';

/** Attaches the bearer token, environment header, verifies single active tab, and expires the session on 401/timeout. */
export const apiInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const mode = inject(ModeService);
  const tabSession = inject(TabSessionService);

  const isAuthOrLogin = req.url.includes('/auth/') || router.url.startsWith('/auth');

  // If this tab is no longer the active tab in the browser, terminate its session silently.
  // Never block auth operations (login, me, logout, password reset, etc.).
  // Never throw an error to the user interface.
  if (!isAuthOrLogin && !tabSession.isActiveTab()) {
    tabSession.handleSuperseded();
    return EMPTY;
  }

  // Absolute JWT lifetime passed: end the session before sending anything.
  if (auth.currentSession() && auth.isExpired() && !isAuthOrLogin) {
    auth.logout(false);
    if (!router.url.startsWith('/auth/login')) {
      void router.navigate(['/auth/login'], { queryParams: { expired: '1' } });
    }
    return throwError(() => new Error('Session expired.'));
  }

  let outgoing = req;
  const token = auth.currentSession()?.accessToken;
  let headers = req.headers;
  if (!headers.has('Accept') && req.responseType !== 'blob') {
    headers = headers.set('Accept', 'application/json');
  }

  if (token && !req.url.includes('/auth/login')) {
    headers = headers.set('Authorization', `Bearer ${token}`);
  }

  if (!headers.has('X-Environment') && !headers.has('x-environment')) {
    headers = headers.set('X-Environment', mode.isTestMode() ? 'Sandbox' : 'Live');
  }

  outgoing = outgoing.clone({ headers, withCredentials: true });

  return next(outgoing).pipe(
    catchError((error: HttpErrorResponse) => {
      const isLoginCall = req.url.includes('/auth/login');
      if (error.status === 401 && !isLoginCall) {
        auth.logout(false);
        if (!router.url.startsWith('/auth/login')) {
          void router.navigate(['/auth/login']);
        }
      }
      return throwError(() => error);
    })
  );
};
