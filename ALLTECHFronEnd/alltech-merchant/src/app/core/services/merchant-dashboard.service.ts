import { Injectable, inject } from '@angular/core';
import { Observable, map, of, catchError } from 'rxjs';

import { ApiService } from './api.service';
import { AuthService } from './auth.service';
import { MerchantDto } from '../../shared/models/merchant';
import {
  MerchantFinancialSummaryDto,
  MerchantLedgerBalanceDto,
  SettlementCalculationResultDto,
  LedgerEntrySummaryDto,
  ProviderVolumeDto
} from '../../shared/models/payment-reports';

export interface MerchantDashboardCardDto {
  key: string;
  label: string;
  value: number;
  formattedValue: string;
  currency: string;
  delta?: string | null;
  positive?: boolean | null;
  status: string;
  hint?: string | null;
}

export interface MerchantTrendPointDto {
  date: string;
  volume: number;
  successRate: number;
}

export interface MerchantAlertDto {
  id: string;
  type: 'fraud' | 'webhook';
  severity: string;
  title: string;
  message: string;
  counter: number;
  actionUrl?: string | null;
  actionLabel?: string | null;
}

export interface MerchantRecentTransactionDto {
  ref: string;
  customer: string;
  method: string;
  amount: number;
  formattedAmount: string;
  status: 'SUCCEEDED' | 'PENDING' | 'FAILED';
  time: string;
  railKey: 'telebirr' | 'mpesa' | 'cbe' | 'bank';
}

export interface MerchantDashboardResponse {
  todaysSales: MerchantDashboardCardDto;
  successRate: MerchantDashboardCardDto;
  pending: MerchantDashboardCardDto;
  balance: MerchantDashboardCardDto;
  trends7Days: MerchantTrendPointDto[];
  trends30Days: MerchantTrendPointDto[];
  latestTransactions: MerchantRecentTransactionDto[];
  alerts: MerchantAlertDto[];
  fraudAlertCount: number;
  asOf: string;
}

export interface DashboardFinancialState {
  merchantId: string;
  summary: MerchantFinancialSummaryDto | null;
  ledger: MerchantLedgerBalanceDto | null;
  settlement: SettlementCalculationResultDto | null;
  entries: LedgerEntrySummaryDto[];
  providers: ProviderVolumeDto[];
}

const REGISTERED_MERCHANT_KEY = 'xpay_registered_merchant';

@Injectable({ providedIn: 'root' })
export class MerchantDashboardService {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);

  /**
   * Resolves the current merchant ID from session cache or GET /merchants/me.
   * Kept for backwards compatibility with legacy modules during phased migration.
   */
  resolveMerchantId(): Observable<string | null> {
    // The signed-in merchant profile is already cached by AuthService (loaded
    // once at login), so reuse it instead of re-requesting GET /merchants/me.
    const current = this.auth.currentMerchant();
    if (current?.id) {
      return of(current.id);
    }

    try {
      const raw = sessionStorage.getItem(REGISTERED_MERCHANT_KEY);
      if (raw) {
        const parsed = JSON.parse(raw) as MerchantDto;
        if (parsed?.id) {
          return of(parsed.id);
        }
      }
    } catch {}

    // Goes through AuthService so this never becomes a second GET /merchants/me.
    return this.auth.refreshMerchantStatus().pipe(
      map((data) => {
        if (data?.id) {
          try {
            sessionStorage.setItem(REGISTERED_MERCHANT_KEY, JSON.stringify(data));
          } catch {}
          return data.id;
        }
        return null;
      })
    );
  }

  /**
   * Retrieves the aggregated merchant dashboard via the Merchant BFF layer.
   * The backend communicates with PaymentApiClient internally, eliminating direct
   * browser calls to Payment.Api.
   */
  getDashboard(): Observable<MerchantDashboardResponse | null> {
    return this.api.get<MerchantDashboardResponse>('merchants/dashboard').pipe(
      map((res) => res.data ?? null),
      catchError(() => of(null))
    );
  }

  /**
   * Legacy method for dashboard data loading. Delegated to getDashboard.
   */
  loadDashboardData(): Observable<MerchantDashboardResponse | null> {
    return this.getDashboard();
  }
}
