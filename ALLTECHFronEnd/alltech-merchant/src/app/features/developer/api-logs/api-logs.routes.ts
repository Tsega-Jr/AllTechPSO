import { Routes } from '@angular/router';
import { ApiLogs } from './api-logs';

export const apiLogRoutes: Routes = [
  { path: 'developer/api-logs', title: 'API Logs · ALL-Tech Payment Merchant', component: ApiLogs }
];