import { Routes } from '@angular/router';
import { Checkout } from './features/checkout/checkout';
import { Success } from './features/success/success';
import { Failed } from './features/failed/failed';
import { Pending } from './features/pending/pending';
import { Expired } from './features/expired/expired';
import { Qr } from './features/qr/qr';

export const routes: Routes = [
  { path: '', redirectTo: 'checkout/demo', pathMatch: 'full' },
  { path: 'checkout/:id', title: 'Checkout · ALL-Tech Payment', component: Checkout },
  { path: 'pending/:id', title: 'Awaiting Confirmation · ALL-Tech Payment', component: Pending },
  { path: 'success/:id', title: 'Payment Confirmed · ALL-Tech Payment', component: Success },
  { path: 'failed/:id', title: 'Payment Failed · ALL-Tech Payment', component: Failed },
  { path: 'expired/:id', title: 'Payment Expired · ALL-Tech Payment', component: Expired },
  { path: 'qr/:id', title: 'Scan QR Code · ALL-Tech Payment', component: Qr },
  { path: '**', redirectTo: 'checkout/demo' }
];
