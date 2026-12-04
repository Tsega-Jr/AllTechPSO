import { Component, OnInit, inject, signal } from '@angular/core';
import { ApiService } from '../../../core/services/api.service';
import { MerchantIntegrationDto } from '../../../shared/models/admin';
import { OwnerUnavailable } from '../../../shared/components/owner-unavailable/owner-unavailable';

interface MerchantIntegrationRow {
  id: string;
  merchantId: string;
  merchantName: string;
  name: string;
  environment: string;
  status: string;
  paymentMethods: string;
}

@Component({
  selector: 'app-merchant-integrations',
  standalone: true,
  imports: [OwnerUnavailable],
  templateUrl: './merchant-integrations.html',
  styleUrl: './merchant-integrations.scss'
})
export class MerchantIntegrations implements OnInit {
  private readonly api = inject(ApiService);

  readonly rows = signal<MerchantIntegrationRow[]>([]);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  /** Payment's merchant-integrations route is still a stub; show the notice instead of data. */
  readonly ownerUnavailable = signal(false);

  ngOnInit(): void { this.load(); }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.ownerUnavailable.set(false);
    this.api.get<MerchantIntegrationDto[]>('merchant-integrations').subscribe({
      next: r => {
        this.rows.set((r.data ?? []).map(mapRow));
        this.loading.set(false);
      },
      error: e => {
        this.rows.set([]);
        if (ApiService.isOwnerUnavailable(e)) {
          this.ownerUnavailable.set(true);
        } else {
          this.error.set(ApiService.errorMessage(e));
        }
        this.loading.set(false);
      }
    });
  }
}

function mapRow(row: MerchantIntegrationDto): MerchantIntegrationRow {
  return {
    id: row.id,
    merchantId: row.merchantId,
    merchantName: row.merchantId,
    name: row.name,
    environment: String(row.environment ?? ''),
    status: String(row.status ?? ''),
    paymentMethods: row.paymentMethods ?? '—'
  };
}
