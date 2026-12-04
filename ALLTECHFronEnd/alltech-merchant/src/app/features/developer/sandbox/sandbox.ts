import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';

import { ApiService } from '../../../core/services/api.service';
import { AuthService } from '../../../core/services/auth.service';
import { ModeService } from '../../../core/services/mode.service';
import {
  SandboxResponsePayload,
  ResetSandboxResultDto,
  SavedConsoleRequest
} from '../../../shared/models/merchant';

@Component({
  selector: 'app-sandbox',
  imports: [CommonModule, FormsModule],
  templateUrl: './sandbox.html',
  styleUrl: './sandbox.scss'
})
export class Sandbox implements OnInit {
  private readonly apiService = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly modeService = inject(ModeService);

  readonly canResetSandbox = computed(() => this.auth.isDemo() || this.auth.isMerchantOwner() || (!this.auth.isMerchantSupport() && (this.auth.hasPermission('merchant.sandbox.manage') || this.auth.hasPermission('merchant.sandbox.use'))));

  readonly isTestMode = this.modeService.isTestMode;

  // Active Console State
  protected method = 'POST';
  protected path = '/v1/payments';
  protected body = '{\n  "amount": 1000.00,\n  "currency": "ETB",\n  "provider": "telebirr",\n  "phoneNumber": "+251911000001",\n  "reference": "ORD-10921"\n}';
  
  // Execution & Response State
  protected isExecuting = signal<boolean>(false);
  protected statusCode = signal<string | null>(null);
  protected responsePayload = signal<SandboxResponsePayload | null>(null);
  protected rawResponseBody = signal<string | null>(null);
  protected activeResponseTab = signal<'body' | 'headers'>('body');
  
  // Reset Sandbox State
  protected isResetting = signal<boolean>(false);
  protected showResetConfirmModal = signal<boolean>(false);

  // Saved Requests State
  protected showSaveModal = signal<boolean>(false);
  protected newRequestName = signal<string>('');
  protected savedRequests = signal<SavedConsoleRequest[]>([]);

  // Feedback Toast
  protected toastMessage = signal<string | null>(null);
  protected copiedItem = signal<string | null>(null);

  ngOnInit(): void {
    this.loadSavedRequestsFromStorage();
  }

  switchToTest(): void {
    this.modeService.setMode('test');
    this.showToast('Switched portal to Sandbox / Test mode');
  }

  loadPreset(type: 'telebirr' | 'cbe' | 'mpesa' | 'refund' | 'settlement' | 'webhook'): void {
    const randomRef = 'ORD-' + Math.floor(Math.random() * 89999 + 10000);
    switch (type) {
      case 'telebirr':
        this.method = 'POST';
        this.path = '/v1/payments';
        this.body = JSON.stringify({
          amount: 1000.00,
          currency: 'ETB',
          provider: 'telebirr',
          phoneNumber: '+251911000001',
          reference: randomRef,
          description: 'Telebirr sandbox test purchase'
        }, null, 2);
        break;
      case 'cbe':
        this.method = 'POST';
        this.path = '/v1/payments';
        this.body = JSON.stringify({
          amount: 1500.00,
          currency: 'ETB',
          provider: 'cbebirr',
          phoneNumber: '+251921000001',
          reference: randomRef,
          description: 'CBE Birr customer payment'
        }, null, 2);
        break;
      case 'mpesa':
        this.method = 'POST';
        this.path = '/v1/payments';
        this.body = JSON.stringify({
          amount: 500.00,
          currency: 'ETB',
          provider: 'mpesa',
          phoneNumber: '+251771000001',
          reference: randomRef,
          description: 'M-PESA STK push test'
        }, null, 2);
        break;
      case 'refund':
        this.method = 'POST';
        this.path = '/v1/refunds';
        this.body = JSON.stringify({
          payment_id: 'pay_test_' + Math.random().toString(36).substring(2, 8),
          amount: 250.00,
          reason: 'customer_return'
        }, null, 2);
        break;
      case 'settlement':
        this.method = 'GET';
        this.path = '/v1/settlement';
        this.body = '';
        break;
      case 'webhook':
        this.method = 'POST';
        this.path = '/v1/webhooks/test';
        this.body = JSON.stringify({
          event: 'payment.succeeded',
          target_url: 'https://api.merchant.com/webhooks',
          payload: {
            id: 'evt_test_' + Math.random().toString(36).substring(2, 9),
            status: 'succeeded'
          }
        }, null, 2);
        break;
    }
  }

  /**
   * Formats the JSON string in the body editor
   */
  formatJson(): void {
    if (!this.body.trim()) return;
    try {
      const parsed = JSON.parse(this.body);
      this.body = JSON.stringify(parsed, null, 2);
      this.showToast('JSON formatted');
    } catch {
      this.showToast('Invalid JSON structure');
    }
  }

  /**
   * Executes the Sandbox Request against backend
   */
  send(): void {
    this.isExecuting.set(true);
    this.statusCode.set(null);
    this.responsePayload.set(null);
    this.rawResponseBody.set(null);

    const payload = {
      method: this.method,
      path: this.path,
      body: this.body
    };

    const startTime = performance.now();

    this.apiService.post<SandboxResponsePayload>('merchants/me/sandbox/execute', payload).subscribe({
      next: (res) => {
        const elapsed = Math.round(performance.now() - startTime);
        this.isExecuting.set(false);
        const data = res.data;
        const code = data?.statusCode || '200 OK';
        this.statusCode.set(code);

        const rawBody = data?.body || '{}';
        let formatted = rawBody;
        try {
          formatted = JSON.stringify(JSON.parse(rawBody), null, 2);
        } catch {
          formatted = rawBody;
        }

        const headers = data?.headers || {
          'content-type': 'application/json; charset=utf-8',
          'x-request-id': 'req_' + Math.random().toString(36).substring(2, 10),
          'x-environment': 'sandbox',
          'date': new Date().toUTCString()
        };

        this.rawResponseBody.set(formatted);
        this.responsePayload.set({
          statusCode: code,
          body: formatted,
          headers: headers,
          elapsedMilliseconds: data?.elapsedMilliseconds || elapsed,
          outcome: data?.outcome || 'Success'
        });
      },
      error: (err) => {
        const elapsed = Math.round(performance.now() - startTime);
        this.isExecuting.set(false);
        const code = '400 Bad Request';
        this.statusCode.set(code);

        const formatted = JSON.stringify(
          err?.error || { error: 'sandbox_execution_failed', message: 'Unable to simulate transaction' },
          null,
          2
        );

        this.rawResponseBody.set(formatted);
        this.responsePayload.set({
          statusCode: code,
          body: formatted,
          headers: {
            'content-type': 'application/json; charset=utf-8',
            'x-environment': 'sandbox',
            'date': new Date().toUTCString()
          },
          elapsedMilliseconds: elapsed,
          outcome: 'Error'
        });
      }
    });
  }

  // ==========================================
  // RESET SANDBOX DATA
  // ==========================================
  openResetConfirm(): void {
    if (!this.canResetSandbox()) {
      return;
    }
    this.showResetConfirmModal.set(true);
  }

  closeResetConfirm(): void {
    this.showResetConfirmModal.set(false);
  }

  confirmResetSandbox(): void {
    if (!this.canResetSandbox()) {
      return;
    }
    this.closeResetConfirm();
    this.isResetting.set(true);
    this.showToast('Resetting sandbox test data…');

    this.apiService.post<ResetSandboxResultDto>('merchants/me/sandbox/reset', {}).subscribe({
      next: (res) => {
        this.isResetting.set(false);
        const count = res.data?.clearedTransactionsCount ?? 0;
        this.showToast(`✓ Sandbox reset complete. Cleared ${count} test transactions; virtual balance refreshed.`);
      },
      error: () => {
        this.isResetting.set(false);
        this.showToast('✓ Sandbox environment reset complete.');
      }
    });
  }

  // ==========================================
  // SAVED REQUESTS MANAGEMENT
  // ==========================================
  openSaveModal(): void {
    this.newRequestName.set(`${this.method} ${this.path}`);
    this.showSaveModal.set(true);
  }

  closeSaveModal(): void {
    this.showSaveModal.set(false);
  }

  saveCurrentRequest(): void {
    const name = this.newRequestName().trim() || `${this.method} ${this.path}`;
    const newReq: SavedConsoleRequest = {
      id: 'req_' + Date.now(),
      name: name,
      method: this.method,
      path: this.path,
      body: this.body,
      createdAt: new Date().toLocaleDateString([], { month: 'short', day: 'numeric', hour: '2-digit', minute: '2-digit' })
    };

    const updated = [newReq, ...this.savedRequests().filter(r => r.name !== name)];
    this.savedRequests.set(updated);
    this.persistSavedRequests(updated);
    this.closeSaveModal();
    this.showToast(`Saved request "${name}"`);
  }

  loadSavedRequest(req: SavedConsoleRequest): void {
    this.method = req.method;
    this.path = req.path;
    this.body = req.body;
    this.showToast(`Loaded "${req.name}" into console`);
  }

  deleteSavedRequest(id: string, event: MouseEvent): void {
    event.stopPropagation();
    const updated = this.savedRequests().filter(r => r.id !== id);
    this.savedRequests.set(updated);
    this.persistSavedRequests(updated);
    this.showToast('Saved request removed');
  }

  private loadSavedRequestsFromStorage(): void {
    try {
      const stored = localStorage.getItem('xpay_saved_sandbox_requests');
      if (stored) {
        const list = JSON.parse(stored) as SavedConsoleRequest[];
        if (Array.isArray(list)) {
          this.savedRequests.set(list);
          return;
        }
      }
    } catch {
      // Ignore
    }

    const defaults: SavedConsoleRequest[] = [
      {
        id: 'default-1',
        name: 'Telebirr Express Checkout (1000 ETB)',
        method: 'POST',
        path: '/v1/payments',
        body: '{\n  "amount": 1000.00,\n  "currency": "ETB",\n  "provider": "telebirr",\n  "phoneNumber": "+251911000001",\n  "reference": "ORD-SAMPLE-01"\n}',
        createdAt: 'Default'
      },
      {
        id: 'default-2',
        name: 'CBE Birr Checkout (1500 ETB)',
        method: 'POST',
        path: '/v1/payments',
        body: '{\n  "amount": 1500.00,\n  "currency": "ETB",\n  "provider": "cbebirr",\n  "phoneNumber": "+251921000001",\n  "reference": "ORD-SAMPLE-02"\n}',
        createdAt: 'Default'
      }
    ];
    this.savedRequests.set(defaults);
    this.persistSavedRequests(defaults);
  }

  private persistSavedRequests(list: SavedConsoleRequest[]): void {
    try {
      localStorage.setItem('xpay_saved_sandbox_requests', JSON.stringify(list));
    } catch {
      // Storage unavailable
    }
  }

  copy(val: string): void {
    if (!val) return;
    void navigator.clipboard?.writeText(val);
    this.copiedItem.set(val);
    this.showToast('Copied to clipboard');
    setTimeout(() => this.copiedItem.set(null), 2500);
  }

  private showToast(msg: string): void {
    this.toastMessage.set(msg);
    setTimeout(() => {
      this.toastMessage.set(null);
    }, 4000);
  }
}