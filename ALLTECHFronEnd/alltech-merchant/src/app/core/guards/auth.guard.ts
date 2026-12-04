import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';

import { AuthService } from '../services/auth.service';
import { TabSessionService } from '../services/tab-session.service';

/** Blocks shell routes until a valid merchant session (real JWT or flagged demo) exists on the active browser tab. */
export const authGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const tabSession = inject(TabSessionService);

  if (!tabSession.isActiveTab()) {
    tabSession.handleSuperseded();
    return router.createUrlTree(['/auth/login']);
  }

  if (!auth.isAuthenticated()) {
    return router.createUrlTree(['/auth/login']);
  }

  if (!auth.isMerchant()) {
    auth.logout(false);
    return router.createUrlTree(['/auth/login'], { queryParams: { unauthorized: '1' } });
  }

  return true;
};