import { Component, OnInit, inject, signal } from '@angular/core';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { SystemSettingDto } from '../../shared/models/admin';

@Component({
  selector: 'app-settings',
  standalone: true,
  imports: [],
  templateUrl: './settings.html',
  styleUrl: './settings.scss'
})
export class Settings implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);

  readonly canUpdate = this.auth.hasPermission('system_settings.edit');

  readonly settings = signal<SystemSettingDto[]>([]);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly activeModule = signal('General');
  readonly editKey = signal<string | null>(null);
  readonly editValue = signal('');
  readonly editSensitive = signal(false);
  readonly saveBusy = signal(false);

  readonly addOpen = signal(false);
  readonly addKey = signal('');
  readonly addValue = signal('');
  readonly addModule = signal('General');
  readonly addDescription = signal('');
  readonly addSensitive = signal(false);
  readonly addBusy = signal(false);

  readonly modules = ['General', 'Security', 'Payment', 'Fees', 'Notifications', 'Risk', 'Audit', 'Merchant', 'Maintenance'];
  private readonly keyPattern = /^[A-Za-z0-9._-]+$/;

  ngOnInit(): void { this.load(); }

  load(): void {
    this.loading.set(true);
    this.api.get<SystemSettingDto[]>('system-settings').subscribe({
      next: r => { this.settings.set(r.data ?? []); this.loading.set(false); },
      error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); }
    });
  }

  filtered(): SystemSettingDto[] {
    return this.settings().filter(s => s.module === this.activeModule());
  }

  startEdit(s: SystemSettingDto): void {
    if (!this.canUpdate) return;
    this.editKey.set(s.key);
    this.editValue.set(s.isSensitive ? '' : s.value);
    this.editSensitive.set(s.isSensitive);
  }

  cancelEdit(): void {
    this.editKey.set(null);
    this.editSensitive.set(false);
  }

  save(): void {
    const key = this.editKey();
    const current = this.settings().find(s => s.key === key);
    if (!key || !current || this.saveBusy()) return;
    this.saveBusy.set(true);
    this.api.put(`system-settings/${encodeURIComponent(key)}`, {
      value: this.editValue().trim() || '***',
      description: current.description,
      module: current.module,
      isSensitive: this.editSensitive()
    }).subscribe({
      next: () => {
        this.saveBusy.set(false);
        this.editKey.set(null);
        this.toast.success('Setting updated.');
        this.load();
      },
      error: e => { this.saveBusy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  openAdd(): void {
    if (!this.canUpdate) return;
    this.addKey.set('');
    this.addValue.set('');
    this.addDescription.set('');
    this.addSensitive.set(false);
    this.addModule.set(this.activeModule());
    this.addOpen.set(true);
  }

  closeAdd(): void {
    if (this.addBusy()) return;
    this.addOpen.set(false);
  }

  add(): void {
    if (!this.canUpdate || this.addBusy()) return;
    const key = this.addKey().trim();
    const value = this.addValue().trim();
    const module = this.addModule();
    const description = this.addDescription().trim() || null;

    if (!key || !this.keyPattern.test(key)) {
      this.toast.error('Key must use letters, digits, dots, underscores, or hyphens.');
      return;
    }
    if (!value) {
      this.toast.error('Value is required.');
      return;
    }
    if (this.settings().some(s => s.key.toLowerCase() === key.toLowerCase())) {
      this.toast.error(`Setting '${key}' already exists.`);
      return;
    }

    this.addBusy.set(true);
    this.api.put(`system-settings/${encodeURIComponent(key)}`, {
      value,
      description,
      module,
      isSensitive: this.addSensitive()
    }).subscribe({
      next: () => {
        this.addBusy.set(false);
        this.addOpen.set(false);
        this.addKey.set('');
        this.addValue.set('');
        this.addDescription.set('');
        this.addSensitive.set(false);
        this.activeModule.set(module);
        this.toast.success('Setting added.');
        this.load();
      },
      error: e => { this.addBusy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  fmtDate(v: string | null): string {
    if (!v) return '—';
    return new Date(v).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' });
  }

  valueOf(e: Event): string { return (e.target as HTMLInputElement).value; }

  checkedOf(e: Event): boolean { return (e.target as HTMLInputElement).checked; }
}
