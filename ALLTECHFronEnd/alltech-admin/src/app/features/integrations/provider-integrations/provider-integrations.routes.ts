import { Routes } from '@angular/router';

// Provider integrations are managed on the Providers screen (features/providers).
export const providerIntegrationsRoutes: Routes = [
  { path: 'integrations/provider-integrations', redirectTo: 'providers', pathMatch: 'full' }
];
