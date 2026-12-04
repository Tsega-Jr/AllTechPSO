import { Component } from '@angular/core';
import { FormsModule } from '@angular/forms';

interface Invoice { number: string; customer: string; amount: string; status: string; due: string; }

@Component({
  selector: 'app-invoices',
  imports: [FormsModule],
  templateUrl: './invoices.html',
  styles: []
})
export class Invoices {
  protected amount = '';
  protected customer = '';
  protected created = false;

  readonly invoices: Invoice[] = [
    { number: 'INV-2031', customer: 'Addis Enterprise', amount: '8,400.00', status: 'PAID', due: '23 Sep' },
    { number: 'INV-2030', customer: 'Nile Logistics', amount: '12,000.00', status: 'PENDING', due: '28 Sep' },
    { number: 'INV-2029', customer: 'Selam Trading', amount: '3,650.00', status: 'OVERDUE', due: '15 Sep' },
    { number: 'INV-2028', customer: 'Horn Foods', amount: '6,200.00', status: 'PAID', due: '12 Sep' }
  ];

  createInvoice(): void {
    this.created = true;
    this.amount = '';
    this.customer = '';
  }
}