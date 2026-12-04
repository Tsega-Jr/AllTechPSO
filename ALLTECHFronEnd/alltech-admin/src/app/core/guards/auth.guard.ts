import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';

import { AuthService } from '../services/auth.service';

export const MFA_SETUP_PATH = '/account/security';

/**
 * Blocks shell routes until a real session (JWT from the Identity API) exists. When policy
 * requires two-factor authentication and the account has not set it up, every shell route
 * except the security page redirects there (the API refuses guarded calls anyway).
 */
export const authGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (!auth.isAuthenticated()) {
    return router.createUrlTree(['/auth/login']);
  }
  if (auth.mfaSetupRequired() && !state.url.startsWith(MFA_SETUP_PATH)) {
    return router.createUrlTree([MFA_SETUP_PATH], { queryParams: { required: 1 } });
  }
  return true;
};
