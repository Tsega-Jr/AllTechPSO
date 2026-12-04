import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/guards/permission.guard';
import { ProviderDetail } from './provider-detail';
import { Providers } from './providers';
import { PROVIDERS_VIEW } from './provider-format';

/** Provider management (ADM-03-T03). Data is owned by the Payment module. */
export const providerRoutes: Routes = [
  // Old sub-page links all land on the provider list; each provider's detail page shows these sections.
  { path: 'providers/credentials', redirectTo: 'providers', pathMatch: 'full' },
  { path: 'providers/endpoints', redirectTo: 'providers', pathMatch: 'full' },
  { path: 'providers/capabilities', redirectTo: 'providers', pathMatch: 'full' },
  { path: 'providers/health', redirectTo: 'providers', pathMatch: 'full' },
  { path: 'providers', title: 'Providers · ALL-Tech Payment Admin', component: Providers, canActivate: [permissionGuard(PROVIDERS_VIEW)] },
  { path: 'providers/:id', title: 'Provider · ALL-Tech Payment Admin', component: ProviderDetail, canActivate: [permissionGuard(PROVIDERS_VIEW)] }
];
