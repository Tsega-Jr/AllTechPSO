import { Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { Observable } from 'rxjs';

import { ApiService } from '../../../core/services/api.service';
import { AuthService } from '../../../core/services/auth.service';
import { ApiResponse } from '../../../shared/models/api-response';
import { MfaRecoveryCodes, MfaSetup, MfaStatus } from '../../../shared/models/identity';

type Step = 'status' | 'setup' | 'codes';

@Component({
  selector: 'app-account-security',
  templateUrl: './security.html',
  styleUrls: ['../../users/users.scss', './security.scss']
})
export class AccountSecurity implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  readonly forced = inject(ActivatedRoute).snapshot.queryParamMap.has('required') || this.auth.mfaSetupRequired();

  readonly step = signal<Step>('status');
  readonly status = signal<MfaStatus | null>(null);
  readonly setup = signal<MfaSetup | null>(null);
  readonly recoveryCodes = signal<string[]>([]);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly note = signal<string | null>(null);
  readonly copied = signal(false);

  readonly code = signal('');
  readonly password = signal('');
  readonly panel = signal<'none' | 'disable' | 'regenerate'>('none');

  ngOnInit(): void {
    this.loadStatus();
  }

  valueOf(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  fmtDate(value: string | null): string {
    return value
      ? new Date(value).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' })
      : '—';
  }

  loadStatus(): void {
    this.api.get<MfaStatus>('auth/mfa').subscribe({
      next: (res) => this.status.set(res.data),
      error: (err) => this.error.set(ApiService.errorMessage(err))
    });
  }

  startSetup(): void {
    this.run<MfaSetup>(this.api.post<MfaSetup>('auth/mfa/setup', {}), (data) => {
      this.setup.set(data);
      this.code.set('');
      this.step.set('setup');
    });
  }

  confirmSetup(): void {
    const code = this.code().trim();
    if (!/^\d{6}$/.test(code)) {
      this.error.set('Enter the 6-digit code your app shows for XPay.');
      return;
    }
    this.run<MfaRecoveryCodes>(this.api.post<MfaRecoveryCodes>('auth/mfa/enable', { code }), (data) => {
      this.recoveryCodes.set(data.recoveryCodes);
      this.setup.set(null);
      this.step.set('codes');
      // The account now has MFA, so a fresh token no longer carries the setup requirement.
      this.auth.refreshSession().subscribe({ error: () => undefined });
    });
  }

  regenerate(): void {
    const code = this.code().trim();
    this.run<MfaRecoveryCodes>(this.api.post<MfaRecoveryCodes>('auth/mfa/recovery-codes', { code }), (data) => {
      this.recoveryCodes.set(data.recoveryCodes);
      this.panel.set('none');
      this.step.set('codes');
    });
  }

  disable(): void {
    this.run<{ message: string }>(this.api.post<{ message: string }>('auth/mfa/disable', { password: this.password(), code: this.code().trim() }), () => {
      this.panel.set('none');
      this.note.set('Two-factor authentication is off.');
      this.loadStatus();
    });
  }

  openPanel(panel: 'disable' | 'regenerate'): void {
    this.panel.set(panel);
    this.code.set('');
    this.password.set('');
    this.error.set(null);
  }

  cancelSetup(): void {
    this.setup.set(null);
    this.step.set('status');
    this.error.set(null);
  }

  copyCodes(): void {
    navigator.clipboard?.writeText(this.recoveryCodes().join('\n')).then(() => this.copied.set(true), () => undefined);
  }

  downloadCodes(): void {
    const text = `XPay recovery codes\nEach code works once. Keep them somewhere safe.\n\n${this.recoveryCodes().join('\n')}\n`;
    const url = URL.createObjectURL(new Blob([text], { type: 'text/plain' }));
    const link = document.createElement('a');
    link.href = url;
    link.download = 'xpay-recovery-codes.txt';
    link.click();
    URL.revokeObjectURL(url);
  }

  finish(): void {
    this.recoveryCodes.set([]);
    this.copied.set(false);
    this.step.set('status');
    this.note.set('Two-factor authentication is on. You will be asked for a code each time you log in.');
    this.loadStatus();
    if (this.forced) {
      this.router.navigate(['/']);
    }
  }

  private run<T>(request: Observable<ApiResponse<T>>, onDone: (data: T) => void): void {
    this.busy.set(true);
    this.error.set(null);
    this.note.set(null);
    request.subscribe({
      next: (res) => {
        this.busy.set(false);
        if (res.data) {
          onDone(res.data);
        }
      },
      error: (err) => {
        this.busy.set(false);
        this.error.set(ApiService.errorMessage(err));
      }
    });
  }
}
