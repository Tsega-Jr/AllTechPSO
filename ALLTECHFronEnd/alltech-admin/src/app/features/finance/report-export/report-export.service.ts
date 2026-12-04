import { Injectable, inject, signal } from '@angular/core';
import { ApiService } from '../../../core/services/api.service';

export type ReportKind = 'transactions' | 'refunds' | 'settlements' | 'payouts';

export interface ReportJob {
  id: string;
  kind: ReportKind;
  label: string;
  filename: string;
  state: 'pending' | 'downloading' | 'done' | 'error';
  error: string | null;
  params: Record<string, string | undefined>;
}

const ENDPOINTS: Record<ReportKind, string> = {
  transactions: 'admin/transactions/export',
  refunds:      'admin/refunds/export',
  settlements:  'admin/settlements/export',
  payouts:      'admin/payouts/export',
};

const LABELS: Record<ReportKind, string> = {
  transactions: 'Transactions',
  refunds:      'Refunds',
  settlements:  'Settlements',
  payouts:      'Payouts',
};

@Injectable({ providedIn: 'root' })
export class ReportExportService {
  private readonly api = inject(ApiService);
  private seq = 0;

  readonly jobs = signal<ReportJob[]>([]);

  queue(kind: ReportKind, params: Record<string, string | undefined> = {}): void {
    const id = `job-${++this.seq}`;
    const now = new Date().toISOString().slice(0, 10);
    const job: ReportJob = {
      id, kind,
      label: `${LABELS[kind]} export`,
      filename: `xpay-${kind}-${now}.csv`,
      state: 'pending',
      error: null,
      params
    };
    this.jobs.update(list => [job, ...list]);
    this.run(id);
  }

  dismiss(id: string): void {
    this.jobs.update(list => list.filter(j => j.id !== id));
  }

  private run(id: string): void {
    const job = this.jobs().find(j => j.id === id);
    if (!job) return;
    this.patch(id, { state: 'downloading' });

    const clean: Record<string, string | number | boolean> = {};
    for (const [k, v] of Object.entries(job.params))
      if (v !== undefined && v !== '') clean[k] = v;

    this.api.getBlob(ENDPOINTS[job.kind], clean).subscribe({
      next: blob => {
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = job.filename;
        a.click();
        URL.revokeObjectURL(url);
        this.patch(id, { state: 'done' });
      },
      error: err => {
        this.patch(id, { state: 'error', error: ApiService.errorMessage(err) });
      }
    });
  }

  private patch(id: string, update: Partial<ReportJob>): void {
    this.jobs.update(list => list.map(j => j.id === id ? { ...j, ...update } : j));
  }
}
