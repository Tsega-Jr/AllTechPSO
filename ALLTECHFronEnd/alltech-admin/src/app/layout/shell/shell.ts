import { Component, OnInit, inject, signal } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { Sidebar } from '../sidebar/sidebar';
import { Topbar } from '../topbar/topbar';
import { LayoutService } from '../../core/services/layout.service';
import { ApiService } from '../../core/services/api.service';
import { MaintenanceWindowDto } from '../../shared/models/admin';

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, Sidebar, Topbar],
  templateUrl: './shell.html',
  styleUrl: './shell.scss'
})
export class Shell implements OnInit {
  readonly layout = inject(LayoutService);
  private readonly api = inject(ApiService);

  readonly maintenance = signal<MaintenanceWindowDto | null>(null);

  ngOnInit(): void {
    this.api.get<MaintenanceWindowDto>('maintenance-windows/active').subscribe({
      next: r => this.maintenance.set(r.data ?? null),
      error: () => {}
    });
  }

  severityTone(s: string): string {
    return ({ info: 'info', warning: 'warn', critical: 'err' } as Record<string, string>)[s] ?? 'info';
  }
}
