import { Component } from '@angular/core';

interface FeeRule { method: string; model: string; rate: string; cap: string; }

@Component({
  selector: 'app-fees',
  templateUrl: './fees.html',
  styles: []
})
export class Fees {
  readonly rules: FeeRule[] = [
    { method: 'Telebirr', model: 'Percentage', rate: '1.75%', cap: 'No cap' },
    { method: 'CBE Birr', model: 'Percentage', rate: '1.90%', cap: 'Max ETB 1,500' },
    { method: 'M-PESA (pending)', model: 'Percentage', rate: '2.00%', cap: 'No cap' },
    { method: 'Bank transfer', model: 'Flat', rate: 'ETB 25', cap: 'None' }
  ];

  readonly estimate = { example: 'A 10,000 ETB Telebirr payment → ETB 175 in fees, you receive 9,825 ETB.' };
}