import { Routes } from '@angular/router';
import { ApiKeys } from './api-keys';
import { permissionGuard } from '../../../core/guards/permission.guard';

export const apiKeyRoutes: Routes = [
  {
    path: 'developer/api-keys',
    title: 'API Keys · ALL-Tech Payment Merchant',
    component: ApiKeys,
    canActivate: [permissionGuard('merchant.apikeys.view')]
  },
  {
    path: 'developer/keys',
    redirectTo: 'developer/api-keys',
    pathMatch: 'full'
  }
];