import { Routes } from '@angular/router';
import { Settings } from './settings';
import { permissionGuard } from '../../core/guards/permission.guard';

export const settingsRoutes: Routes = [
  {
    path: 'settings',
    title: 'Settings · ALL-Tech Payment Merchant',
    component: Settings,
    canActivate: [permissionGuard('merchant.settings.view')]
  }
];