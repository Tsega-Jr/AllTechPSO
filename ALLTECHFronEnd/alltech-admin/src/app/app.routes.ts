import { Routes } from '@angular/router';
import { accountSecurityRoutes } from './features/account/security/security.routes';
import { authGuard } from './core/guards/auth.guard';
import { Shell } from './layout/shell/shell';

// Auth
import { authLoginRoutes } from './features/auth/login/login.routes';
import { authForgotPasswordRoutes } from './features/auth/forgot-password/forgot-password.routes';
import { authResetPasswordRoutes } from './features/auth/reset-password/reset-password.routes';

// Existing route files (keep as-is)
import { userRoutes } from './features/users/users.routes';
import { roleRoutes } from './features/roles/roles.routes';
import { integrationHealthRoutes } from './features/integrations/integration-health/integration-health.routes';
import { integrationLogsRoutes } from './features/integrations/integration-logs/integration-logs.routes';
import { merchantIntegrationsRoutes } from './features/integrations/merchant-integrations/merchant-integrations.routes';
import { providerCapabilitiesRoutes } from './features/integrations/provider-capabilities/provider-capabilities.routes';
import { providerCredentialsRoutes } from './features/integrations/provider-credentials/provider-credentials.routes';
import { providerEndpointsRoutes } from './features/integrations/provider-endpoints/provider-endpoints.routes';
import { financeRoutes } from './features/finance/finance.routes';
import { providerIntegrationsRoutes } from './features/integrations/provider-integrations/provider-integrations.routes';
import { providerRoutes } from './features/providers/providers.routes';

// New feature components
import { Dashboard } from './features/dashboard/dashboard';
import { Placeholder } from './features/placeholder/placeholder';
import { Merchants } from './features/merchants/merchants';
import { MerchantDetail } from './features/merchants/merchant-detail';
import { MerchantApplications } from './features/merchants/merchant-applications';
import { Risk } from './features/risk/risk';
import { approvalRoutes } from './features/approvals/approvals.routes';
import { feeRoutes } from './features/fees/fees.routes';
import { Audit } from './features/audit/audit';
import { Settings } from './features/settings/settings';
import { DocumentTypes } from './features/document-types/document-types';
import { SystemHealth } from './features/system/system-health';
import { MerchantIntegrations } from './features/integrations/merchant-integrations/merchant-integrations';
import { FeatureFlags } from './features/feature-flags/feature-flags';
import { OperationalAlerts } from './features/operational-alerts/operational-alerts';
import { ConfigurationVersions } from './features/configuration-versions/configuration-versions';
import { MaintenanceWindows } from './features/maintenance-windows/maintenance-windows';
import { MerchantConfiguration } from './features/merchant-configuration/merchant-configuration';
import { Transactions } from './features/transactions/transactions';
import { PaymentAttempts } from './features/payment-attempts/payment-attempts';

const shellRoutes: Routes = [
  { path: '', title: 'Dashboard · ALL-Tech Payment Admin', component: Dashboard },
  ...accountSecurityRoutes,

  // Merchant Management
  { path: 'merchants', title: 'Merchants · ALL-Tech Payment Admin', component: Merchants },
  { path: 'merchants/applications', title: 'Applications · ALL-Tech Payment Admin', component: MerchantApplications },
  { path: 'merchants/integrations', title: 'Merchant Integrations · ALL-Tech Payment Admin', component: MerchantIntegrations },
  { path: 'merchant-configuration', title: 'Merchant Configuration · ALL-Tech Payment Admin', component: MerchantConfiguration },
  { path: 'merchants/configuration', redirectTo: 'merchant-configuration', pathMatch: 'full' },
  { path: 'merchants/:id', title: 'Merchant Details · ALL-Tech Payment Admin', component: MerchantDetail },

  // Payments
  { path: 'transactions', title: 'Transactions · ALL-Tech Payment Admin', component: Transactions },
  { path: 'payment-attempts', title: 'Payment Attempts · ALL-Tech Payment Admin', component: PaymentAttempts },
  { path: 'payments', title: 'Payments · ALL-Tech Payment Admin', component: Placeholder },

  // Providers
  ...providerRoutes,

  // Money
  // Financial Configuration → Fee Management (Admin-owned)
  ...feeRoutes,
  // Financial Operations: refunds, settlements, payouts, schedules, reconciliation, ledger, disputes
  // (read from Payment; changes go through approvals)
  ...financeRoutes,

  // Risk
  { path: 'risk', title: 'Risk Dashboard · ALL-Tech Payment Admin', component: Risk },
  { path: 'risk/alerts', redirectTo: 'risk', pathMatch: 'full' },

  // Approvals & Workflows
  ...approvalRoutes,

  // Administration
  { path: 'audit', title: 'Audit Logs · ALL-Tech Payment Admin', component: Audit },
  { path: 'settings', title: 'System Settings · ALL-Tech Payment Admin', component: Settings },
  { path: 'configuration', redirectTo: 'settings', pathMatch: 'full' },
  { path: 'configuration-versions', title: 'Configuration Versions · ALL-Tech Payment Admin', component: ConfigurationVersions },
  { path: 'feature-flags', title: 'Feature Flags · ALL-Tech Payment Admin', component: FeatureFlags },
  { path: 'alerts', title: 'Operational Alerts · ALL-Tech Payment Admin', component: OperationalAlerts },
  { path: 'document-types', title: 'Document Types · ALL-Tech Payment Admin', component: DocumentTypes },

  // System
  { path: 'system/health', title: 'API Health · ALL-Tech Payment Admin', component: SystemHealth },
  { path: 'system/notifications', title: 'Notifications · ALL-Tech Payment Admin', component: Placeholder },
  { path: 'maintenance-windows', title: 'Maintenance Windows · ALL-Tech Payment Admin', component: MaintenanceWindows },

  // 403
  { path: '403', title: 'Access Denied · ALL-Tech Payment Admin', component: Placeholder },

  // Existing route files spread in
  ...userRoutes,
  ...roleRoutes,
  ...merchantIntegrationsRoutes,
  ...providerIntegrationsRoutes,
  ...providerCredentialsRoutes,
  ...providerEndpointsRoutes,
  ...providerCapabilitiesRoutes,
  ...integrationHealthRoutes,
  ...integrationLogsRoutes,
];

export const routes: Routes = [
  {
    path: '',
    component: Shell,
    canActivate: [authGuard],
    canActivateChild: [authGuard],
    children: shellRoutes
  },
  { path: 'login', redirectTo: 'auth/login', pathMatch: 'full' },
  ...authLoginRoutes,
  ...authForgotPasswordRoutes,
  ...authResetPasswordRoutes,
  { path: '**', redirectTo: '' }
];
