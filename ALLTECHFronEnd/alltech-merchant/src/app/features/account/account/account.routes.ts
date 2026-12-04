import { Routes } from '@angular/router';
import { permissionGuard } from '../../../core/guards/permission.guard';
import { Account } from './account';

export const accountRoutes: Routes = [
  {
    path: 'account',
    title: 'Merchant Account & Onboarding · ALL-Tech Payment',
    canActivate: [permissionGuard('merchant.settings.view')],
    component: Account
  }
];
