import { Routes } from '@angular/router';
import { ForgotPassword } from './forgot-password';

export const authForgotPasswordRoutes: Routes = [
  { path: 'auth/forgot-password', title: 'Reset password · ALL-Tech Payment', component: ForgotPassword }
];