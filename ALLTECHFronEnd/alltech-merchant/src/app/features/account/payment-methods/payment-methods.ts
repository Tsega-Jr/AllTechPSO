import { Component } from '@angular/core';

interface MethodSetting { method: string; label: string; status: string; feeType: string; feeValue: string; }

@Component({
  selector: 'app-payment-methods',
  templateUrl: './payment-methods.html',
  styles: []
})
export class PaymentMethods {
  readonly methods: MethodSetting[] = [
    { method: 'Telebirr', label: 'Mobile money (Ethio Telecom)', status: 'LIVE', feeType: 'Per txn', feeValue: '1.75%' },
    { method: 'CBE Birr', label: 'Bank fintech (Commercial Bank)', status: 'LIVE', feeType: 'Per txn', feeValue: '1.90%' },
    { method: 'M-PESA', label: 'Mobile money (Safaricom)', status: 'PENDING', feeType: 'Per txn', feeValue: '2.00%' },
    { method: 'Bank transfer', label: 'Direct bank settlement', status: 'LIVE', feeType: 'Flat', feeValue: 'ETB 25' }
  ];
}