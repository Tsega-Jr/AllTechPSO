import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import Swal from 'sweetalert2';
import { MaintenanceWindowDto, CreateMaintenanceWindowRequest } from '../../shared/models/admin';
import { PagedResult } from '../../shared/models/identity';

@Component({
  selector: 'app-maintenance-windows',
  standalone: true,
  imports: [FormsModule],
  templateUrl: './maintenance-windows.html',
  styleUrl: './maintenance-windows.scss'
})
export class MaintenanceWindows implements OnInit {
  private readonly api   = inject(ApiService);
  private readonly auth  = inject(AuthService);
  private readonly toast = inject(ToastService);

  readonly canEdit = this.auth.hasPermission('system_settings.edit');
  readonly canView = this.auth.hasPermission('system_settings.view');

  readonly items   = signal<MaintenanceWindowDto[]>([]);
  readonly loading = signal(false);
  readonly error   = signal<string | null>(null);
  readonly formOpen = signal(false);
  readonly saving   = signal(false);

  form: CreateMaintenanceWindowRequest = this.emptyForm();

  readonly allServices = ['Identity API', 'Merchant API', 'Admin API', 'Payment API'];

  ngOnInit(): void { if (this.canView) this.load(); }

  load(): void {
    this.loading.set(true);
    this.api.get<PagedResult<MaintenanceWindowDto>>('maintenance-windows', { pageSize: 50 }).subscribe({
      next: r => { this.items.set(r.data?.items ?? []); this.loading.set(false); },
      error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); }
    });
  }

  openForm(): void { this.form = this.emptyForm(); this.formOpen.set(true); }
  closeForm(): void { this.formOpen.set(false); }

  save(): void {
    if (this.saving()) return;
    this.saving.set(true);
    this.api.post<MaintenanceWindowDto>('maintenance-windows', this.form).subscribe({
      next: () => { this.saving.set(false); this.formOpen.set(false); this.toast.success('Maintenance window created.'); this.load(); },
      error: e => { this.saving.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  delete(id: string): void {
    Swal.fire({
      title: 'Delete Maintenance Window?',
      text: 'Are you sure you want to delete this maintenance window?',
      icon: 'warning',
      showCancelButton: true,
      confirmButtonText: 'Yes, delete',
      cancelButtonText: 'Cancel',
      confirmButtonColor: '#c93b2b',
      cancelButtonColor: '#61737F',
      reverseButtons: true,
      focusCancel: true,
      customClass: {
        popup: 'xpay-swal-popup'
      }
    }).then(result => {
      if (result.isConfirmed) {
        this.api.delete(`maintenance-windows/${id}`).subscribe({
          next: () => { this.toast.success('Deleted.'); this.load(); },
          error: e => this.toast.error(ApiService.errorMessage(e))
        });
      }
    });
  }

  toggleService(svc: string): void {
    const list = this.form.affectedServices;
    const idx = list.indexOf(svc);
    if (idx === -1) list.push(svc); else list.splice(idx, 1);
  }

  hasService(svc: string): boolean { return this.form.affectedServices.includes(svc); }

  readonly now = new Date();

  isActive(w: MaintenanceWindowDto): boolean {
    const t = this.now.getTime();
    return new Date(w.startsAtUtc).getTime() <= t && t <= new Date(w.endsAtUtc).getTime();
  }

  isEnded(w: MaintenanceWindowDto): boolean {
    return new Date(w.endsAtUtc).getTime() < this.now.getTime();
  }

  severityTone(s: string): string {
    return ({ info: 'ok', warning: 'warn', critical: 'err' } as Record<string, string>)[s] ?? 'muted';
  }

  fmtDate(v: string): string {
    return new Date(v).toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' });
  }

  private emptyForm(): CreateMaintenanceWindowRequest {
    const now = new Date();
    const later = new Date(now.getTime() + 2 * 60 * 60 * 1000);
    return {
      title: '',
      message: '',
      startsAtUtc: now.toISOString().slice(0, 16),
      endsAtUtc: later.toISOString().slice(0, 16),
      affectedServices: [],
      severity: 'info'
    };
  }
}
