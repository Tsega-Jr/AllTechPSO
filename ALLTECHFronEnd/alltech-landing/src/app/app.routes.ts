import { Routes } from '@angular/router';
import { Home } from './features/home/home';

export const routes: Routes = [
  { path: '', title: 'ALL-Tech Payment — Ethiopian Multi-Provider Payment Gateway', component: Home },
  { path: '**', redirectTo: '' }
];