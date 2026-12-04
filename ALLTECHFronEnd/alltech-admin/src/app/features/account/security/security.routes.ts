import { Routes } from '@angular/router';

export const accountSecurityRoutes: Routes = [
  { path: 'account/security', title: 'Account security · XPay Admin', loadComponent: () => import('./security').then((m) => m.AccountSecurity) }
];
