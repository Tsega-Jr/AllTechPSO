import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';

import { AuthService } from '../services/auth.service';
import { ToastService } from '../services/toast.service';
import { ApiService } from '../services/api.service';

/** Attaches the bearer token, keeps JSON + cookies, and expires the session on 401/timeout. */
export const apiInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const toast = inject(ToastService);

  // Absolute JWT lifetime passed: end the session before sending anything.
  if (auth.currentSession() && auth.isExpired() && !req.url.includes('/auth/login')) {
    auth.logout();
    if (!router.url.startsWith('/auth/login')) {
      void router.navigate(['/auth/login'], { queryParams: { expired: '1' } });
    }
    toast.error('Your session expired. Please log in again.');
    return throwError(() => new Error('Session expired.'));
  }

  let outgoing = req;
  const token = auth.currentSession()?.accessToken;
  let headers = req.headers.set('Accept', 'application/json');

  if (token && !req.url.includes('/auth/login')) {
    headers = headers.set('Authorization', `Bearer ${token}`);
  }

  outgoing = outgoing.clone({ headers, withCredentials: true });

  return next(outgoing).pipe(
    catchError((error: HttpErrorResponse) => {
      const isLoginCall = req.url.includes('/auth/login');
      if (error.status === 401 && !isLoginCall) {
        auth.logout();
        if (!router.url.startsWith('/auth/login')) {
          void router.navigate(['/auth/login']);
        }
      }

      const mutating = req.method !== 'GET' && req.method !== 'HEAD';
      if (mutating || error.status === 401) {
        toast.error(ApiService.errorMessage(error));
      }

      return throwError(() => error);
    })
  );
};