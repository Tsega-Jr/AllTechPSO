import { inject } from '@angular/core';
import { Router, Routes } from '@angular/router';

import { authGuard } from './core/guards/auth.guard';
import { AuthService } from './core/services/auth.service';
import { ModeService } from './core/services/mode.service';
import { Shell } from './layout/shell/shell';
import { dashboardRoutes } from './features/dashboard/dashboard.routes';
import { transactionRoutes } from './features/transactions/transactions.routes';
import { refundRoutes } from './features/refunds/refunds.routes';
import { invoiceRoutes } from './features/invoices/invoices.routes';
import { paymentLinkRoutes } from './features/payment-links/payment-links.routes';
import { settlementRoutes } from './features/settlement/settlement.routes';
import { reportRoutes } from './features/reports/reports.routes';
import { customerRoutes } from './features/customers/customers.routes';
import { userRoutes } from './features/users/users.routes';
import { settingsRoutes } from './features/settings/settings.routes';
import { apiKeyRoutes } from './features/developer/api-keys/api-keys.routes';
import { webhookRoutes } from './features/developer/webhooks/webhooks.routes';
import { apiLogRoutes } from './features/developer/api-logs/api-logs.routes';
import { sandboxRoutes } from './features/developer/sandbox/sandbox.routes';
import { accountRoutes } from './features/account/account/account.routes';
import { branchRoutes } from './features/account/branches/branches.routes';
import { paymentMethodsRoutes } from './features/account/payment-methods/payment-methods.routes';
import { feeRoutes } from './features/account/fees/fees.routes';
import { authLoginRoutes } from './features/auth/login/login.routes';
import { authSignupRoutes } from './features/auth/signup/signup.routes';
import { authForgotPasswordRoutes } from './features/auth/forgot-password/forgot-password.routes';
import { authResetPasswordRoutes } from './features/auth/reset-password/reset-password.routes';
import { authAcceptInviteRoutes } from './features/auth/accept-invite/accept-invite.routes';
import { settlementAccountRoutes } from './features/account/settlement-account/settlement-account.routes';
import { payoutRoutes } from './features/payouts/payouts.routes';

const portalRoutes: Routes = [
  ...dashboardRoutes,
  ...transactionRoutes,
  ...refundRoutes,
  ...payoutRoutes,
  ...invoiceRoutes,
  ...paymentLinkRoutes,
  ...settlementRoutes,
  ...reportRoutes,
  ...customerRoutes,
  ...userRoutes,
  ...settingsRoutes,
  ...apiKeyRoutes,
  ...webhookRoutes,
  ...apiLogRoutes,
  ...sandboxRoutes,
  {
    path: 'developer/dashboard',
    canActivate: [() => {
      const auth = inject(AuthService);
      const router = inject(Router);
      if (auth.isMerchantOwner()) {
        return router.parseUrl('/dashboard');
      }
      return true;
    }],
    loadComponent: () => import('./features/dashboard/dashboard').then(m => m.Dashboard)
  },
  ...accountRoutes,
  { path: 'business-information', redirectTo: 'account', pathMatch: 'full' },
  { path: 'kyc', redirectTo: 'account', pathMatch: 'full' },
  { path: 'balance', redirectTo: 'settlement', pathMatch: 'full' },
  { path: 'refund', redirectTo: 'refunds', pathMatch: 'full' },
  {
    path: 'settlement-account',
    redirectTo: () => {
      const mode = inject(ModeService);
      const router = inject(Router);
      return router.parseUrl(mode.resolvePath('/account') + '?tab=settlement');
    },
    pathMatch: 'full'
  },
  { path: 'payment-settings', redirectTo: 'payment-methods', pathMatch: 'full' },
  { path: 'setting', redirectTo: 'settings', pathMatch: 'full' },
  ...branchRoutes,
  ...paymentMethodsRoutes,
  ...feeRoutes
];

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
  {
    path: '',
    component: Shell,
    canActivate: [authGuard],
    children: portalRoutes
  },
  ...authLoginRoutes,
  ...authSignupRoutes,
  ...authForgotPasswordRoutes,
  ...authResetPasswordRoutes,
  ...authAcceptInviteRoutes,
  { path: '**', redirectTo: 'dashboard' }
];
