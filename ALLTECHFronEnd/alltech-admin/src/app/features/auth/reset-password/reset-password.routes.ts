import { Routes } from '@angular/router';
import { ResetPassword } from './reset-password';

export const authResetPasswordRoutes: Routes = [
  { path: 'auth/reset-password', title: 'Set new password · ALL-Tech Payment', component: ResetPassword }
];