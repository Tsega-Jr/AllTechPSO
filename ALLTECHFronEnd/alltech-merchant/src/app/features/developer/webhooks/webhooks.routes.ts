import { Routes } from '@angular/router';
import { Webhooks } from './webhooks';
import { permissionGuard } from '../../../core/guards/permission.guard';

export const webhookRoutes: Routes = [
  {
    path: 'developer/webhooks',
    title: 'Webhooks · ALL-Tech Payment Merchant',
    component: Webhooks,
    canActivate: [permissionGuard('merchant.webhooks.view')]
  }
];