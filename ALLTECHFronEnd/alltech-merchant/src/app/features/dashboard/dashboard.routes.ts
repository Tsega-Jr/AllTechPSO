import { inject } from '@angular/core';
import { Router, Routes } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import { Dashboard } from './dashboard';

export const dashboardRoutes: Routes = [
  {
    path: 'dashboard',
    title: 'Dashboard · ALL-Tech Payment Merchant',
    canActivate: [() => {
      const auth = inject(AuthService);
      const router = inject(Router);
      if (!auth.hasPermission('merchant.dashboard.view')) {
        if (auth.hasPermission('merchant.apilogs.view')) {
          return router.parseUrl('/developer/dashboard');
        }
        if (auth.hasPermission('merchant.reports.view')) {
          return router.parseUrl('/reports');
        }
      }
      return true;
    }],
    component: Dashboard
  }
];