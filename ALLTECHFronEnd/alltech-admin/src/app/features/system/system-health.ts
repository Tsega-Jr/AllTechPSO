import { Component, OnInit, inject, signal } from '@angular/core';
import { ApiService } from '../../core/services/api.service';

interface ServicePing { service: string; version: string; status: string; database: string; timestampUtc: string; }
interface HealthEntry { name: string; status: 'ok' | 'warn' | 'down'; latency: string; url: string; }

@Component({
  selector: 'app-system-health',
  standalone: true,
  imports: [],
  templateUrl: './system-health.html',
  styleUrl: './system-health.scss'
})
export class SystemHealth implements OnInit {
  private readonly api = inject(ApiService);

  readonly services: HealthEntry[] = [
    { name: 'Identity API', status: 'ok', latency: '—', url: 'http://localhost:7091' },
    { name: 'Merchant API', status: 'ok', latency: '—', url: 'http://localhost:7092' },
    { name: 'Admin API',    status: 'ok', latency: '—', url: 'http://localhost:7093' },
    { name: 'Payment API',  status: 'ok', latency: '—', url: 'http://localhost:7094' }
  ];

  readonly pings = signal<Record<string, ServicePing | null>>({});
  readonly loading = signal(false);
  readonly checkedAt = signal<string | null>(null);

  ngOnInit(): void { this.checkAll(); }

  checkAll(): void {
    this.loading.set(true);
    this.api.ping().subscribe({
      next: r => {
        if (r.data) {
          this.pings.update(p => ({ ...p, [r.data!.service]: r.data }));
        }
        this.loading.set(false);
        this.checkedAt.set(new Date().toLocaleTimeString('en-GB'));
      },
      error: () => { this.loading.set(false); this.checkedAt.set(new Date().toLocaleTimeString('en-GB')); }
    });
  }

  tone(status: string): string {
    if (status === 'ok' || status === 'Healthy') return 'ok';
    if (status === 'warn' || status === 'Degraded') return 'warn';
    return 'down';
  }
}
