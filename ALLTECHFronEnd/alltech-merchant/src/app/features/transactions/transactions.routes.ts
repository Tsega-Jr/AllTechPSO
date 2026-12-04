import { Routes } from '@angular/router';
import { permissionGuard } from '../../core/guards/permission.guard';
import { Transactions } from './transactions';

export const transactionRoutes: Routes = [
  {
    path: 'transactions',
    title: 'Transactions · ALL-Tech Payment Merchant',
    canActivate: [permissionGuard('merchant.transactions.view')],
    component: Transactions
  }
];