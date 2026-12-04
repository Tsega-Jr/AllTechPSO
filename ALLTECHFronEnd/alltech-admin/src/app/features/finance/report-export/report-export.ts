import { Component, inject, signal } from '@angular/core';
import { ReportExportService, ReportKind } from './report-export.service';

@Component({
  selector: 'app-report-export',
  standalone: true,
  template: `
    <div class="export-tray">
      <button class="tray-toggle" type="button" (click)="open.set(!open())">
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
          <path d="M12 3v12m0 0 4-4m-4 4-4-4"/><path d="M5 17v3h14v-3"/>
        </svg>
        Export reports
        @if (pendingCount()) { <span class="tray-badge">{{ pendingCount() }}</span> }
      </button>

      @if (open()) {
        <div class="tray-panel">
          <div class="tray-head">
            <strong>Report exports</strong>
            <button class="icon-btn" type="button" (click)="open.set(false)" aria-label="Close">✕</button>
          </div>

          <div class="tray-form">
            <label class="field">
              <span>Report type</span>
              <select [value]="kind()" (change)="setKind(valueOf($event))">
                <option value="transactions">Transactions</option>
                <option value="refunds">Refunds</option>
                <option value="settlements">Settlements</option>
                <option value="payouts">Payouts</option>
              </select>
            </label>
            <label class="field">
              <span>From date</span>
              <input type="date" [value]="startDate()" (change)="startDate.set(valueOf($event))" />
            </label>
            <label class="field">
              <span>To date</span>
              <input type="date" [value]="endDate()" (change)="endDate.set(valueOf($event))" />
            </label>
            <button class="btn btn-primary btn-sm" type="button" (click)="queue()">Queue download</button>
          </div>

          @if (svc.jobs().length) {
            <ul class="job-list">
              @for (job of svc.jobs(); track job.id) {
                <li class="job-row" [attr.data-state]="job.state">
                  <div class="job-info">
                    <span class="job-label">{{ job.label }}</span>
                    <span class="job-file">{{ job.filename }}</span>
                    @if (job.error) { <span class="job-error">{{ job.error }}</span> }
                  </div>
                  <div class="job-actions">
                    @if (job.state === 'downloading') {
                      <span class="spinner-xs"></span>
                    } @else if (job.state === 'error') {
                      <button class="btn btn-ghost btn-xs" type="button" (click)="retry(job.id, job.kind, job.params)">Retry</button>
                    }
                    <button class="icon-btn-sm" type="button" (click)="svc.dismiss(job.id)" aria-label="Dismiss">✕</button>
                  </div>
                </li>
              }
            </ul>
          } @else {
            <p class="tray-empty">No exports queued.</p>
          }
        </div>
      }
    </div>
  `,
  styles: [`
    .export-tray { position: relative; display: inline-block; }
    .tray-toggle { display: inline-flex; align-items: center; gap: 7px; padding: 7px 13px; border: 1px solid #dce5ec; border-radius: 8px; background: #fff; color: var(--xpay-dark-blue); cursor: pointer; font: inherit; font-size: .8rem; font-weight: 600; }
    .tray-toggle svg { width: 15px; height: 15px; }
    .tray-toggle:hover { border-color: var(--xpay-bright-blue); background: #f4fafd; }
    .tray-badge { display: inline-grid; min-width: 18px; height: 18px; place-items: center; padding: 0 4px; border-radius: 999px; background: var(--xpay-dark-blue); color: #fff; font-size: .65rem; font-weight: 700; }
    .tray-panel { position: absolute; top: calc(100% + 8px); right: 0; z-index: 60; width: 340px; border: 1px solid #dce5ec; border-radius: 12px; background: #fff; box-shadow: 0 12px 32px rgba(15,37,69,.14); }
    .tray-head { display: flex; justify-content: space-between; align-items: center; padding: 14px 16px 10px; border-bottom: 1px solid #edf1f4; }
    .tray-head strong { font-size: .88rem; color: var(--xpay-navy); }
    .tray-form { display: flex; flex-direction: column; gap: 10px; padding: 14px 16px; border-bottom: 1px solid #edf1f4; }
    .field { display: flex; flex-direction: column; gap: 4px; font-size: .78rem; color: #657587; }
    .field select, .field input { height: 34px; padding: 6px 10px; border: 1px solid #dfe7ed; border-radius: 7px; background: #fff; font: inherit; font-size: .78rem; }
    .job-list { margin: 0; padding: 8px 0; list-style: none; max-height: 220px; overflow-y: auto; }
    .job-row { display: flex; justify-content: space-between; align-items: center; gap: 10px; padding: 9px 16px; border-bottom: 1px solid #f3f6f8; }
    .job-row:last-child { border-bottom: 0; }
    .job-info { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
    .job-label { font-size: .78rem; font-weight: 600; color: var(--xpay-navy); }
    .job-file { font-size: .68rem; color: #8a98a6; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .job-error { font-size: .68rem; color: #b42318; }
    .job-row[data-state='done'] .job-label { color: #157a56; }
    .job-row[data-state='error'] .job-label { color: #b42318; }
    .job-actions { display: flex; align-items: center; gap: 6px; flex-shrink: 0; }
    .spinner-xs { width: 14px; height: 14px; border: 2px solid #d9e7ef; border-top-color: var(--xpay-dark-blue); border-radius: 50%; animation: spin .7s linear infinite; }
    @keyframes spin { to { transform: rotate(360deg); } }
    .icon-btn { width: 26px; height: 26px; border: 0; background: transparent; color: #8a98a6; cursor: pointer; font-size: 1rem; line-height: 1; }
    .icon-btn-sm { width: 22px; height: 22px; border: 0; background: transparent; color: #8a98a6; cursor: pointer; font-size: .9rem; line-height: 1; }
    .tray-empty { padding: 14px 16px; margin: 0; color: #8a98a6; font-size: .78rem; }
  `]
})
export class ReportExport {
  readonly svc = inject(ReportExportService);

  readonly open = signal(false);
  readonly kind = signal<ReportKind>('transactions');
  readonly startDate = signal('');
  readonly endDate = signal('');

  readonly pendingCount = () => this.svc.jobs().filter(j => j.state === 'downloading' || j.state === 'pending').length;

  setKind(value: string): void { this.kind.set(value as ReportKind); }

  queue(): void {
    this.svc.queue(this.kind(), {
      startDate: this.startDate() ? new Date(`${this.startDate()}T00:00:00`).toISOString() : undefined,
      endDate:   this.endDate()   ? new Date(`${this.endDate()}T23:59:59.999`).toISOString() : undefined,
    });
  }

  retry(id: string, kind: ReportKind, params: Record<string, string | undefined>): void {
    this.svc.dismiss(id);
    this.svc.queue(kind, params);
  }

  valueOf(event: Event): string {
    return (event.target as HTMLSelectElement | HTMLInputElement).value;
  }
}
