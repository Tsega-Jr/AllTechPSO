import { inject } from '@angular/core';
import { Router, Routes } from '@angular/router';

export const paymentMethodsRoutes: Routes = [
  {
    path: 'payment-methods',
    redirectTo: () => inject(Router).createUrlTree(['/settings'], { queryParams: { tab: 'payment-settings' } })
  }
];
