import { Routes } from '@angular/router';
import { Users } from './users';
import { permissionGuard } from '../../core/guards/permission.guard';

export const userRoutes: Routes = [
  {
    path: 'users',
    title: 'Users & Roles · ALL-Tech Payment Merchant',
    component: Users,
    canActivate: [permissionGuard('merchant.users.manage')]
  }
];