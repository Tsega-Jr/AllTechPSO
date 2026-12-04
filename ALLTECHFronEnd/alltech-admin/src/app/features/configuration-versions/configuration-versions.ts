import { Component, OnInit, inject, signal } from '@angular/core';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { ConfigurationVersionDto } from '../../shared/models/admin';

@Component({
  selector: 'app-configuration-versions',
  standalone: true,
  imports: [],
  templateUrl: './configuration-versions.html',
  styleUrl: './configuration-versions.scss'
})
export class ConfigurationVersions implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);

  readonly canCreate = this.auth.hasPermission('configuration.create');
  readonly canApprove = this.auth.hasPermission('configuration.approve');
  readonly canEdit = this.auth.hasPermission('configuration.edit');

  readonly items = signal<ConfigurationVersionDto[]>([]);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly statusFilter = signal('');
  readonly modalOpen = signal(false);
  readonly modalBusy = signal(false);
  readonly configKey = signal('');
  readonly value = signal('{}');
  readonly busyId = signal<string | null>(null);

  ngOnInit(): void { this.load(); }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.get<ConfigurationVersionDto[]>('configuration-versions').subscribe({
      next: r => {
        const rows = r.data ?? [];
        const status = this.statusFilter();
        this.items.set(status ? rows.filter(x => x.status === status) : rows);
        this.loading.set(false);
      },
      error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); }
    });
  }

  openCreate(): void {
    this.configKey.set('');
    this.value.set('{}');
    this.modalOpen.set(true);
  }

  closeModal(): void { if (!this.modalBusy()) this.modalOpen.set(false); }

  create(): void {
    if (this.modalBusy() || !this.configKey().trim()) return;
    this.modalBusy.set(true);
    this.api.post<ConfigurationVersionDto>('configuration-versions', {
      configKey: this.configKey().trim(),
      merchantId: null,
      value: this.value().trim() || '{}'
    }).subscribe({
      next: () => {
        this.modalBusy.set(false);
        this.modalOpen.set(false);
        this.toast.success('Draft configuration version created.');
        this.load();
      },
      error: e => { this.modalBusy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  approve(row: ConfigurationVersionDto): void {
    if (!this.canApprove || this.busyId()) return;
    this.busyId.set(row.id);
    this.api.post(`configuration-versions/${row.id}/approve`, { effectiveFromUtc: null }).subscribe({
      next: () => { this.busyId.set(null); this.toast.success('Version approved.'); this.load(); },
      error: e => { this.busyId.set(null); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  retire(row: ConfigurationVersionDto): void {
    if (!this.canEdit || this.busyId()) return;
    this.busyId.set(row.id);
    this.api.post(`configuration-versions/${row.id}/retire`, {}).subscribe({
      next: () => { this.busyId.set(null); this.toast.success('Version retired.'); this.load(); },
      error: e => { this.busyId.set(null); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  fmtDate(v: string | null): string {
    if (!v) return '—';
    return new Date(v).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' });
  }

  valueOf(e: Event): string { return (e.target as HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement).value; }
}
