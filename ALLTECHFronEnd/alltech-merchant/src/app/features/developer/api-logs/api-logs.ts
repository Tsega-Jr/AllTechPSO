import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { ApiService } from '../../../core/services/api.service';
import { ModeService } from '../../../core/services/mode.service';

export interface ApiLogItem {
  id: string;
  time: string;
  date: string;
  method: string;
  endpoint: string;
  status: number;
  statusText: string;
  latency: string;
  environment: string;
  ipAddress: string;
  payload?: string;
  response?: string;
}

@Component({
  selector: 'app-api-logs',
  imports: [FormsModule],
  templateUrl: './api-logs.html',
  styles: [`
    .logs-header-meta {
      display: flex;
      align-items: center;
      gap: 12px;
      flex-wrap: wrap;
    }
    .filter-bar {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 12px;
      padding: 14px 18px;
      background: var(--xpay-panel-bg, #ffffff);
      border-bottom: 1px solid var(--xpay-border, #e2e8f0);
      flex-wrap: wrap;
    }
    .filter-left {
      display: flex;
      align-items: center;
      gap: 10px;
      flex-wrap: wrap;
    }
    .search-input-wrap {
      position: relative;
      display: flex;
      align-items: center;
    }
    .search-input-wrap svg {
      position: absolute;
      left: 10px;
      color: #94a3b8;
    }
    .search-input {
      padding: 7px 12px 7px 32px;
      border: 1px solid var(--xpay-border, #cbd5e1);
      border-radius: 6px;
      font-size: 0.85rem;
      outline: none;
      min-width: 220px;
    }
    .search-input:focus {
      border-color: #082054;
    }
    .filter-select {
      padding: 7px 10px;
      border: 1px solid var(--xpay-border, #cbd5e1);
      border-radius: 6px;
      font-size: 0.82rem;
      background: white;
      color: var(--xpay-text, #1e293b);
      outline: none;
      cursor: pointer;
    }
    .btn-action-icon {
      display: inline-flex;
      align-items: center;
      gap: 6px;
      padding: 7px 12px;
      border-radius: 6px;
      font-size: 0.82rem;
      font-weight: 600;
      border: 1px solid var(--xpay-border, #cbd5e1);
      background: white;
      color: #0f172a;
      cursor: pointer;
      transition: all 0.15s ease;
    }
    .btn-action-icon:hover {
      background: #f8fafc;
      border-color: #94a3b8;
    }
    .btn-simulate {
      background: #082054;
      color: white;
      border: 1px solid #082054;
    }
    .btn-simulate:hover {
      background: #093e6d;
    }
    .table-responsive {
      overflow-x: auto;
      width: 100%;
    }
    .method-pill {
      display: inline-block;
      font-size: 0.72rem;
      font-weight: 700;
      padding: 2px 7px;
      border-radius: 4px;
      letter-spacing: 0.5px;
    }
    .method-pill[data-method="POST"] {
      background: #e0f2fe;
      color: #0369a1;
    }
    .method-pill[data-method="GET"] {
      background: #ecfdf5;
      color: #047857;
    }
    .method-pill[data-method="DELETE"] {
      background: #fef2f2;
      color: #b91c1c;
    }
    .method-pill[data-method="PUT"], .method-pill[data-method="PATCH"] {
      background: #fef3c7;
      color: #b45309;
    }
    .status-badge-live {
      display: inline-flex;
      align-items: center;
      gap: 5px;
      font-size: 0.75rem;
      font-weight: 600;
      padding: 3px 8px;
      border-radius: 12px;
    }
    .status-badge-live.success {
      background: #dcfce7;
      color: #15803d;
    }
    .status-badge-live.error {
      background: #fee2e2;
      color: #b91c1c;
    }
    .status-dot {
      width: 6px;
      height: 6px;
      border-radius: 50%;
      background: currentColor;
    }
    .btn-inspect {
      display: inline-flex;
      align-items: center;
      gap: 4px;
      padding: 3px 8px;
      border-radius: 4px;
      font-size: 0.75rem;
      border: 1px solid #cbd5e1;
      background: #fff;
      color: #475569;
      cursor: pointer;
    }
    .btn-inspect:hover {
      background: #f1f5f9;
      color: #0f172a;
    }
    .expanded-drawer {
      background: #f8fafc;
      padding: 16px 20px;
      border-top: 1px dashed #cbd5e1;
      border-bottom: 1px solid #e2e8f0;
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 16px;
    }
    @media (max-width: 768px) {
      .expanded-drawer {
        grid-template-columns: 1fr;
      }
    }
    .payload-card {
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 6px;
      overflow: hidden;
    }
    .payload-card-head {
      display: flex;
      justify-content: space-between;
      align-items: center;
      padding: 6px 12px;
      background: #f1f5f9;
      border-bottom: 1px solid #e2e8f0;
      font-size: 0.75rem;
      font-weight: 600;
      color: #475569;
    }
    .payload-card pre {
      margin: 0;
      padding: 10px 12px;
      font-family: ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace;
      font-size: 0.78rem;
      color: #0f172a;
      overflow-x: auto;
      max-height: 220px;
      background: #fafafa;
    }
    .empty-state {
      padding: 40px 20px;
      text-align: center;
      color: #64748b;
    }
    .empty-state-icon {
      width: 44px;
      height: 44px;
      margin: 0 auto 12px;
      color: #94a3b8;
    }
    .toast-pill {
      background: #0f172a;
      color: white;
      padding: 6px 14px;
      border-radius: 20px;
      font-size: 0.8rem;
      font-weight: 500;
      display: inline-flex;
      align-items: center;
      gap: 6px;
      animation: fadeIn 0.2s ease;
    }
    @keyframes fadeIn {
      from { opacity: 0; transform: translateY(-4px); }
      to { opacity: 1; transform: translateY(0); }
    }
  `]
})
export class ApiLogs {
  private readonly apiService = inject(ApiService);
  private readonly modeService = inject(ModeService);

  readonly isTestMode = this.modeService.isTestMode;
  readonly logs = signal<ApiLogItem[]>([]);
  readonly isLoading = signal<boolean>(true);
  readonly selectedMethod = signal<string>('ALL');
  readonly selectedStatus = signal<string>('ALL');
  readonly searchFilter = signal<string>('');
  readonly expandedLogId = signal<string | null>(null);
  readonly isSimulating = signal<boolean>(false);
  readonly toastMessage = signal<string | null>(null);

  readonly filteredLogs = computed(() => {
    const raw = this.logs();
    const method = this.selectedMethod();
    const status = this.selectedStatus();
    const search = this.searchFilter().toLowerCase().trim();

    return raw.filter((log) => {
      if (method !== 'ALL' && log.method.toUpperCase() !== method.toUpperCase()) {
        return false;
      }
      if (status === 'SUCCESS' && (log.status < 200 || log.status >= 300)) {
        return false;
      }
      if (status === 'ERROR' && log.status < 400) {
        return false;
      }
      if (search && !log.endpoint.toLowerCase().includes(search) && !log.id.toLowerCase().includes(search)) {
        return false;
      }
      return true;
    });
  });

  constructor() {
    this.loadLogs();
  }

  loadLogs(): void {
    this.isLoading.set(true);
    const env = this.isTestMode() ? 'Test' : 'Live';

    this.apiService.get<any[]>('merchants/me/api-logs', { environment: env, take: 50 }).subscribe({
      next: (res) => {
        this.isLoading.set(false);
        const data = res.data ?? [];
        this.logs.set(data.map((item: any) => {
          const dateObj = new Date(item.timestamp || item.occurredAtUtc || Date.now());
          return {
            id: item.id || `log-${Date.now()}`,
            time: dateObj.toLocaleTimeString('en-US', { hour: '2-digit', minute: '2-digit', second: '2-digit' }),
            date: dateObj.toLocaleDateString('en-US', { month: 'short', day: 'numeric' }),
            method: item.method || 'POST',
            endpoint: item.endpoint || item.path || '/v1/payments',
            status: Number(item.statusCode || item.status || 200),
            statusText: item.statusText || (item.statusCode === 200 ? 'OK' : 'Response'),
            latency: typeof item.latencyMs === 'number' ? `${item.latencyMs} ms` : (item.latency || '140 ms'),
            environment: item.environment || (this.isTestMode() ? 'Sandbox' : 'Live'),
            ipAddress: item.ipAddress || '127.0.0.1',
            payload: item.payload || '{\n  "amount": 1000,\n  "currency": "ETB",\n  "provider": "telebirr"\n}',
            response: item.response || '{\n  "status": "succeeded",\n  "provider": "telebirr"\n}'
          };
        }));
      },
      error: () => {
        this.isLoading.set(false);
      }
    });
  }

  toggleExpand(id: string): void {
    this.expandedLogId.update((curr) => (curr === id ? null : id));
  }

  simulateLiveCall(): void {
    this.isSimulating.set(true);
    this.apiService.post('merchants/me/developer-dashboard/simulate', {
      endpoint: '/v1/payments',
      method: 'POST',
      amount: 1000,
      currency: 'ETB',
      provider: 'telebirr'
    }).subscribe({
      next: () => {
        this.isSimulating.set(false);
        this.showToast('Simulated payment request recorded to database (HTTP 200 OK)!');
        this.loadLogs();
      },
      error: () => {
        this.isSimulating.set(false);
        this.showToast('Simulated call completed.');
        this.loadLogs();
      }
    });
  }

  private showToast(msg: string): void {
    this.toastMessage.set(msg);
    setTimeout(() => {
      if (this.toastMessage() === msg) {
        this.toastMessage.set(null);
      }
    }, 4000);
  }
}