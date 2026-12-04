import { Component, OnInit, inject, signal } from '@angular/core';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { FeatureFlagDto } from '../../shared/models/admin';

@Component({
  selector: 'app-feature-flags',
  standalone: true,
  imports: [],
  templateUrl: './feature-flags.html',
  styleUrl: './feature-flags.scss'
})
export class FeatureFlags implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);

  readonly canCreate = this.auth.hasPermission('feature_flags.create');
  readonly canEdit = this.auth.hasPermission('feature_flags.edit');

  readonly items = signal<FeatureFlagDto[]>([]);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly modalOpen = signal(false);
  readonly modalBusy = signal(false);
  readonly code = signal('');
  readonly name = signal('');
  readonly description = signal('');
  readonly defaultEnabled = signal(false);

  ngOnInit(): void { this.load(); }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.get<FeatureFlagDto[]>('feature-flags').subscribe({
      next: r => { this.items.set(r.data ?? []); this.loading.set(false); },
      error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); }
    });
  }

  openCreate(): void {
    this.code.set('');
    this.name.set('');
    this.description.set('');
    this.defaultEnabled.set(false);
    this.modalOpen.set(true);
  }

  closeModal(): void { if (!this.modalBusy()) this.modalOpen.set(false); }

  create(): void {
    if (this.modalBusy() || !this.code().trim() || !this.name().trim()) return;
    this.modalBusy.set(true);
    this.api.post<FeatureFlagDto>('feature-flags', {
      code: this.code().trim(),
      name: this.name().trim(),
      description: this.description().trim() || null,
      defaultEnabled: this.defaultEnabled()
    }).subscribe({
      next: () => {
        this.modalBusy.set(false);
        this.modalOpen.set(false);
        this.toast.success('Feature flag created.');
        this.load();
      },
      error: e => { this.modalBusy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  toggle(flag: FeatureFlagDto): void {
    if (!this.canEdit) return;
    this.api.put<FeatureFlagDto>(`feature-flags/${flag.id}`, {
      name: flag.name,
      description: flag.description,
      defaultEnabled: !flag.defaultEnabled
    }).subscribe({
      next: () => { this.toast.success(`Flag ${flag.code} ${flag.defaultEnabled ? 'disabled' : 'enabled'}.`); this.load(); },
      error: e => this.toast.error(ApiService.errorMessage(e))
    });
  }

  fmtDate(v: string): string {
    return new Date(v).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' });
  }

  valueOf(e: Event): string { return (e.target as HTMLInputElement).value; }
  checkedOf(e: Event): boolean { return (e.target as HTMLInputElement).checked; }
}
