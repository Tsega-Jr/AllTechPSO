import { Routes } from '@angular/router';
import { Users } from './users';

export const userRoutes: Routes = [
  { path: 'users', title: 'Staff Users · ALL-Tech Payment Admin', component: Users },
  {
    path: 'merchant-users',
    title: 'Merchant Users · ALL-Tech Payment Admin',
    component: Users,
    data: { userType: 'Merchant' }
  }
];