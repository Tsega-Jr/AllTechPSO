import { inject } from '@angular/core';
import { ActivatedRouteSnapshot, CanActivateFn, Router } from '@angular/router';

import { AuthService } from '../services/auth.service';

/**
 * Functional guard that ensures the current user holds the required permission.
 * Can be used as `permissionGuard('merchant.users.manage')` or via `data: { permission: '...' }`.
 */
export function permissionGuard(requiredPermission?: string): CanActivateFn {
  return (route: ActivatedRouteSnapshot) => {
    const auth = inject(AuthService);
    const router = inject(Router);

    if (auth.isDemo()) {
      return true;
    }

    const permission = requiredPermission || (route.data?.['permission'] as string | undefined);
    if (!permission) {
      return true;
    }

    if (!auth.hasPermission(permission)) {
      const redirectPath = auth.hasPermission('merchant.dashboard.view')
        ? '/dashboard'
        : (auth.hasPermission('merchant.apilogs.view') ? '/developer/dashboard' : '/reports');
      return router.createUrlTree([redirectPath], {
        queryParams: { denied: '1', required: permission }
      });
    }

    return true;
  };
}
