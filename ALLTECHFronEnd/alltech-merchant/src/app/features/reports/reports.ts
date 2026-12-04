import { Component } from '@angular/core';

interface ReportCard { title: string; description: string; }

@Component({
  selector: 'app-reports',
  templateUrl: './reports.html',
  styles: []
})
export class Reports {
  readonly reports: ReportCard[] = [
    { title: 'Transaction report', description: 'Every payment, filterable by date, method and status. Export as CSV.' },
    { title: 'Settlement report', description: 'Payout batches issued to your settlement account and their status.' },
    { title: 'Fees breakdown', description: 'ALL-Tech Payment fees charged per transaction by payment method.' },
    { title: 'Refund report', description: 'All refunds requested and their current processing state.' },
    { title: 'Sales by customer', description: 'Lifetime spend, frequency and recent activity per customer.' },
    { title: 'Daily snapshot', description: 'End-of-day summary: volume, count, success rate and outstanding settlement.' }
  ];

  readonly lastGenerated = 'Report generation is wired to the reporting module; exports below are scaffold placeholders.';
}