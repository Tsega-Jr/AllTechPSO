import { Routes } from '@angular/router';
import { Login } from './login';

export const authLoginRoutes: Routes = [
  { path: 'auth/login', title: 'Log in · ALL-Tech Payment Merchant', component: Login }
];