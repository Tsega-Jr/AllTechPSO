import { Component, OnInit, inject, signal } from '@angular/core';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { OperationalAlertDto } from '../../shared/models/admin';

@Component({
  selector: 'app-operational-alerts',
  standalone: true,
  imports: [],
  templateUrl: './operational-alerts.html',
  styleUrl: './operational-alerts.scss'
})
export class OperationalAlerts implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);

  readonly canManage = this.auth.hasPermission('operational_alerts.manage');
  readonly items = signal<OperationalAlertDto[]>([]);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly statusFilter = signal('');
  readonly severityFilter = signal('');
  readonly busyId = signal<string | null>(null);

  ngOnInit(): void { this.load(); }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.get<OperationalAlertDto[]>('operational-alerts', {
      status: this.statusFilter() || undefined,
      severity: this.severityFilter() || undefined
    }).subscribe({
      next: r => { this.items.set(r.data ?? []); this.loading.set(false); },
      error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); }
    });
  }

  acknowledge(a: OperationalAlertDto): void {
    if (!this.canManage || this.busyId()) return;
    this.busyId.set(a.id);
    this.api.post(`operational-alerts/${a.id}/acknowledge`, { note: null }).subscribe({
      next: () => { this.busyId.set(null); this.toast.success('Alert acknowledged.'); this.load(); },
      error: e => { this.busyId.set(null); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  resolve(a: OperationalAlertDto): void {
    if (!this.canManage || this.busyId()) return;
    this.busyId.set(a.id);
    this.api.post(`operational-alerts/${a.id}/resolve`, { note: null }).subscribe({
      next: () => { this.busyId.set(null); this.toast.success('Alert resolved.'); this.load(); },
      error: e => { this.busyId.set(null); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  fmtDate(v: string | null): string {
    if (!v) return '—';
    return new Date(v).toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' });
  }

  valueOf(e: Event): string { return (e.target as HTMLSelectElement).value; }
}
