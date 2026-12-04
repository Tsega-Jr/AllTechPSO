import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { Observable, catchError, forkJoin, interval, map, of } from 'rxjs';

import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { MerchantNameCache } from '../../core/services/merchant-names.service';
import { ApiResponse } from '../../shared/models/api-response';
import { ApprovalSummaryDto } from '../../shared/models/approval';
import { PagedResult } from '../../shared/models/identity';
import { AdminFinancialSummaryDto, AdminTransactionDto, AdminTransactionPage } from '../../shared/models/payment';
import { APPROVAL_ACCESS } from '../approvals/approval-format';

/** A read made from the browser with the user's token. Null in a signal means "not permitted". */
interface Live<T> {
  status: 'ok' | 'unavailable';
  data: T | null;
}

export interface FinanceQueueItem {
  key: string;
  label: string;
  hint: string;
  path: string;
  query: Record<string, string> | null;
  count: number | null;
  status: 'ok' | 'unavailable';
}

export interface RecentRow {
  id: string;
  ref: string;
  merchant: string;
  method: string;
  amount: string;
  status: string;
  time: string;
}

type SectionStatus = 'ok' | 'stale' | 'unavailable' | 'no_data';

export interface KpiCard {
  key: string;
  label: string;
  value: string | null;
  unit: string | null;
  delta: string | null;
  positive: boolean | null;
  status: SectionStatus;
  paymentScoped: boolean;
}

export interface DashboardSection<T> {
  status: SectionStatus;
  asOf: string;
  data: T | null;
}

export interface ProviderHealth {
  name: string;
  status: string;
  tone: string;
  latency: string | null;
}

export interface MethodShare {
  name: string;
  share: number;
}

export interface RecentTxn {
  ref: string;
  merchant: string;
  method: string;
  amount: string;
  status: string;
  time: string;
}

export interface WorkQueueLink {
  label: string;
  path: string;
  count: number | null;
  status: SectionStatus;
}

export interface WorkQueue {
  links: WorkQueueLink[];
}

export interface DashboardOverview {
  asOf: string;
  kpis: KpiCard[];
  providerHealth: DashboardSection<ProviderHealth[]>;
  methodMix: DashboardSection<MethodShare[]>;
  recentTransactions: DashboardSection<RecentTxn[]>;
  workQueue: DashboardSection<WorkQueue>;
}

export interface DashboardTrends {
  days: number;
  asOf: string;
  series: DashboardSection<{ date: string; volume: number | null; successRate: number | null }[]>;
}

export interface ChartPoint {
  label: string;
  volume: number | null;
  successRate: number | null;
  x: number;
  y: number;
}

/** Splits values into runs of consecutive non-null points so gaps stay visible. */
function segmentsOf<T extends { value: number | null }>(points: T[]): (T & { value: number })[][] {
  const segments: (T & { value: number })[][] = [];
  let current: (T & { value: number })[] = [];
  for (const p of points) {
    if (p.value == null) {
      if (current.length) segments.push(current);
      current = [];
    } else {
      current.push(p as T & { value: number });
    }
  }
  if (current.length) segments.push(current);
  return segments;
}

/** Sparkline path in a 120×30 viewBox; empty when there are fewer than two real values. */
export function sparklinePath(values: (number | null)[]): string {
  const real = values.filter((v): v is number => v != null);
  if (real.length < 2) return '';
  const width = 120;
  const height = 30;
  const pad = 3;
  const min = Math.min(...real);
  const max = Math.max(...real);
  const span = max - min || 1;
  const stepX = width / Math.max(1, values.length - 1);
  const indexed = values.map((value, i) => ({
    value,
    x: +(i * stepX).toFixed(1),
    y: value == null ? 0 : +(height - pad - ((value - min) / span) * (height - pad * 2)).toFixed(1)
  }));
  return segmentsOf(indexed)
    .map(seg => seg.map((p, i) => `${i === 0 ? 'M' : 'L'}${p.x},${p.y}`).join(' '))
    .join(' ');
}

export interface EnhancedKpi {
  key: string;
  label: string;
  value: string;
  subValue?: string;
  delta: string;
  positive: boolean;
  icon: string;
  tone: 'primary' | 'success' | 'warning' | 'purple' | 'coral';
  sparkline: string;
}

@Component({
  selector: 'app-dashboard',
  imports: [RouterLink],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.scss'
})
export class Dashboard implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly merchants = inject(MerchantNameCache);
  private readonly destroyRef = inject(DestroyRef);

  readonly range = signal<7 | 30 | 'today'>('today');
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly overview = signal<DashboardOverview | null>(null);
  readonly trends = signal<DashboardTrends | null>(null);
  readonly chartMetric = signal<'volume' | 'successRate'>('volume');
  readonly hoveredPoint = signal<ChartPoint | null>(null);

  readonly canViewPayments = this.auth.hasPermission('payments.view')
    || this.auth.hasPermission('payments.manage');
  readonly canViewSettlements = this.auth.hasPermission('settlement.view')
    || this.auth.hasPermission('settlement.manage');
  readonly canViewApprovals = APPROVAL_ACCESS.some(p => this.auth.hasPermission(p));

  // Payment's staff API needs the user's token, so these are read here rather than by Admin's backend.
  readonly refundSummary = signal<Live<AdminFinancialSummaryDto> | null>(null);
  readonly settlementSummary = signal<Live<AdminFinancialSummaryDto> | null>(null);
  readonly payoutSummary = signal<Live<AdminFinancialSummaryDto> | null>(null);
  readonly riskSummary = signal<Live<AdminFinancialSummaryDto> | null>(null);
  readonly openExceptions = signal<Live<number> | null>(null);
  readonly openDisputes = signal<Live<number> | null>(null);
  readonly approvalSummary = signal<Live<ApprovalSummaryDto> | null>(null);
  readonly recentTxns = signal<Live<AdminTransactionDto[]> | null>(null);
  readonly liveLoaded = signal(false);

  /**
   * Totals over the loaded trend series. The success rate is weighted by volume across days that
   * had volume, so a quiet day does not count the same as a busy one.
   */
  readonly rangeTotals = computed(() => {
    const series = this.trends()?.series?.data ?? [];
    const withVolume = series.filter(p => p.volume != null);
    if (!withVolume.length) return null;
    const volume = withVolume.reduce((a, p) => a + p.volume!, 0);
    const rated = series.filter(p => !!p.volume && p.successRate != null);
    const ratedVolume = rated.reduce((a, p) => a + p.volume!, 0);
    const successRate = ratedVolume
      ? rated.reduce((a, p) => a + p.volume! * p.successRate!, 0) / ratedVolume
      : null;
    return { volume, successRate };
  });

  // ─── Computed Chart Calculations ──────────────────────────────────────────
  readonly chartData = computed(() => {
    const metric = this.chartMetric();
    const width = 640;
    const height = 180;
    const paddingX = 40;
    const paddingY = 24;

    const rawSeries = this.trends()?.series?.data ?? [];
    const dataPoints = rawSeries.map(p => ({
      label: p.date.length > 5 ? p.date.slice(5) : p.date,
      volume: p.volume,
      successRate: p.successRate
    }));

    const valueOf = (p: { volume: number | null; successRate: number | null }) =>
      metric === 'volume' ? p.volume : p.successRate;
    const values = dataPoints.map(valueOf).filter((v): v is number => v != null);
    const minVal = values.length ? Math.min(...values) : 0;
    const maxVal = values.length ? Math.max(...values) : 0;
    const rangeVal = (maxVal - minVal) === 0 ? 1 : (maxVal - minVal);

    // x is based on the full index so missing days leave a visible gap.
    const stepX = (width - paddingX * 2) / Math.max(1, dataPoints.length - 1);
    const plotHeight = height - paddingY * 2;

    const positioned = dataPoints.map((p, i) => {
      const value = valueOf(p);
      const x = Math.round(paddingX + i * stepX);
      const y = value == null
        ? 0
        : Math.round(paddingY + plotHeight - ((value - minVal) / rangeVal) * plotHeight);
      return { ...p, value, x, y };
    });

    const segments = segmentsOf(positioned);
    const points: ChartPoint[] = segments.flat().map(p => ({
      label: p.label,
      volume: p.volume,
      successRate: p.successRate,
      x: p.x,
      y: p.y
    }));

    // Smooth curve per run of real values; a lone point gets only a dot.
    const bottomY = height - 10;
    let linePath = '';
    let areaPath = '';
    for (const seg of segments) {
      if (seg.length < 2) continue;
      let path = `M ${seg[0].x} ${seg[0].y}`;
      for (let i = 1; i < seg.length; i++) {
        const prev = seg[i - 1];
        const cur = seg[i];
        const cx = prev.x + (cur.x - prev.x) / 2;
        path += ` C ${cx} ${prev.y}, ${cx} ${cur.y}, ${cur.x} ${cur.y}`;
      }
      const last = seg[seg.length - 1];
      linePath += `${linePath ? ' ' : ''}${path}`;
      areaPath += `${areaPath ? ' ' : ''}${path} L ${last.x} ${bottomY} L ${seg[0].x} ${bottomY} Z`;
    }

    // Formatted labels for axes
    const formatValue = (v: number) => metric === 'volume' ? this.formatCompactAmount(v) : `${v.toFixed(1)}%`;
    const formattedMax = values.length ? formatValue(maxVal) : '—';
    const formattedMin = values.length ? formatValue(minVal) : '—';

    const totals = this.rangeTotals();
    const totalVolume = totals ? this.formatCurrency(totals.volume) : '—';
    const avgRate = totals?.successRate != null ? `${totals.successRate.toFixed(1)}%` : '—';

    // Thin the x-axis on long ranges; empty labels keep the spacing aligned with the points.
    const labelEvery = Math.max(1, Math.ceil(dataPoints.length / 8));
    const axisLabels = dataPoints.map((p, i) =>
      i % labelEvery === 0 || i === dataPoints.length - 1 ? p.label : '');

    // Payment only reports the last 7 days, so a 30-day range starts with empty days.
    const first = dataPoints[0];
    const hasLeadingGap = (this.trends()?.days ?? 0) > 7
      && !!first && first.volume == null && first.successRate == null;

    return {
      points,
      linePath,
      areaPath,
      formattedMax,
      formattedMin,
      totalVolume,
      avgRate,
      axisLabels,
      hasLeadingGap,
      width,
      height
    };
  });

  // ─── Enhanced KPI Cards ──────────────────────────────────────────────────
  readonly kpiCards = computed<EnhancedKpi[]>(() => {
    const rawCards = this.overview()?.kpis ?? [];
    const map: Record<string, KpiCard> = {};
    for (const c of rawCards) map[c.key] = c;

    const series = this.trends()?.series?.data ?? [];
    const paymentSub = (card: KpiCard | undefined, okText: string) =>
      card?.status === 'ok' ? okText
        : card?.status === 'no_data' ? 'No completed payments yet'
        : 'Payment metrics unavailable';

    // On 7/30 days the payment cards use the trends series; "Today" uses the overview.
    const range = this.range();
    const trends = this.trends();
    const useRange = range !== 'today';
    const rangeReady = useRange && trends?.days === range;
    const totals = rangeReady ? this.rangeTotals() : null;
    const period = range === 30 ? 'Last 30 days' : 'Last 7 days';
    const rangeSub = (has: boolean, okText: string) =>
      !rangeReady ? 'Loading…'
        : trends?.series.status === 'unavailable' ? 'Payment metrics unavailable'
        : has ? okText
        : 'No completed payments in range';

    const volumeDelta = useRange ? null : this.dayOverDay(series.map(p => p.volume), 'percent');
    const rateDelta = useRange ? null : this.dayOverDay(series.map(p => p.successRate), 'points');

    const risk = this.riskSummary();
    const approvals = this.approvalSummary();
    const loadingOr = (text: string) => this.liveLoaded() ? text : 'Loading…';
    const alertsAndApplications = [
      map['openAlerts']?.value != null ? `${map['openAlerts'].value} open alerts` : null,
      map['pendingApprovals']?.value != null ? `${map['pendingApprovals'].value} merchant applications` : null
    ].filter(Boolean).join(' · ');

    const cards: EnhancedKpi[] = [
      {
        key: 'volume',
        label: 'Gross Volume',
        value: useRange
          ? (totals ? this.formatCurrency(totals.volume) : '—')
          : (map['volume']?.value ? `ETB ${map['volume'].value}` : '—'),
        subValue: useRange
          ? rangeSub(!!totals, `All attempts · ${period}`)
          : paymentSub(map['volume'], 'Since 00:00 UTC (03:00 Addis)'),
        delta: volumeDelta?.text ?? '',
        positive: volumeDelta?.positive ?? true,
        icon: 'volume',
        tone: 'primary',
        sparkline: sparklinePath(series.map(p => p.volume))
      },
      {
        key: 'successRate',
        label: 'Success Rate',
        value: useRange
          ? (totals?.successRate != null ? `${totals.successRate.toFixed(1)}%` : '—')
          : (map['successRate']?.value ? `${map['successRate'].value}%` : '—'),
        subValue: useRange
          ? rangeSub(totals?.successRate != null, `${period} · SLA 98.0%`)
          : paymentSub(map['successRate'], 'Since 00:00 UTC · SLA 98.0%'),
        delta: rateDelta?.text ?? '',
        positive: rateDelta?.positive ?? true,
        icon: 'target',
        tone: 'success',
        sparkline: sparklinePath(series.map(p => p.successRate))
      },
      {
        key: 'activeMerchants',
        label: 'Active Merchants',
        value: map['activeMerchants']?.value ?? '—',
        subValue: map['pendingReviews']?.value ? `${map['pendingReviews'].value} pending review` : 'Merchant counts',
        delta: map['activeMerchants']?.delta ?? '',
        positive: true,
        icon: 'store',
        tone: 'purple',
        sparkline: ''
      },
      {
        key: 'risk',
        label: 'Open risk items',
        value: risk?.status === 'ok' && risk.data ? String(risk.data.count) : '—',
        subValue: !risk ? 'No access to risk data'
          : risk.status === 'unavailable' ? 'Payment unavailable'
          : risk.data ? `${risk.data.byStatus['open_cases'] ?? 0} open cases · ${risk.data.byStatus['open_alerts'] ?? 0} screening flags`
          : loadingOr('Risk cases & screening flags'),
        delta: '',
        positive: true,
        icon: 'shield',
        tone: 'coral',
        sparkline: ''
      },
      {
        key: 'awaitingMe',
        label: 'Approvals awaiting you',
        value: approvals?.status === 'ok' && approvals.data ? String(approvals.data.awaitingMe ?? 0) : '—',
        subValue: !approvals ? (alertsAndApplications || 'No access to approvals')
          : approvals.status === 'unavailable' ? 'Approvals unavailable'
          : loadingOr(alertsAndApplications || 'Requests you can decide'),
        delta: '',
        positive: true,
        icon: 'tasks',
        tone: 'warning',
        sparkline: ''
      }
    ];

    return cards;
  });

  // ─── Payment Methods Mix with Donut & Bars ────────────────────────────────
  readonly methodMixData = computed(() => {
    const raw = this.overview()?.methodMix?.data;
    const palette = ['#009FB5', '#8b5cf6', '#1d9b6e', '#f59e0b', '#ec4899'];
    const items = (raw && raw.length > 0)
      ? raw.map((m, i) => ({
          name: m.name,
          share: m.share,
          volume: `${m.share}% volume`,
          color: palette[i % palette.length]
        }))
      : [];

    // Compute SVG donut circle offsets (circumference for r=68 is 2 * PI * 68 = 427.25)
    const circumference = 427.25;
    let accumulated = 0;
    const donutSegments = items.map(item => {
      const strokeLength = (item.share / 100) * circumference;
      const strokeOffset = -accumulated;
      accumulated += strokeLength;
      return {
        ...item,
        dashArray: `${strokeLength} ${circumference}`,
        dashOffset: strokeOffset
      };
    });

    return {
      items: donutSegments,
      circumference
    };
  });

  // ─── Provider Health Telemetry ────────────────────────────────────────────
  readonly providerHealthItems = computed<ProviderHealth[]>(() => {
    return this.overview()?.providerHealth?.data ?? [];
  });

  readonly activeProviders = computed(() => {
    const items = this.providerHealthItems();
    return { active: items.filter(p => p.tone === 'good').length, total: items.length };
  });

  readonly workQueueLinks = computed<WorkQueueLink[]>(() => {
    return this.overview()?.workQueue?.data?.links ?? [];
  });

  // ─── Finance Queue ────────────────────────────────────────────────────────
  /** Counts match the screens they link to; a source the user may not read is left out. */
  readonly financeQueue = computed<FinanceQueueItem[]>(() => {
    const items: FinanceQueueItem[] = [];
    const fromSummary = (
      source: Live<AdminFinancialSummaryDto> | null,
      key: string, label: string, hint: string, path: string,
      statuses: string[], query: Record<string, string> | null
    ) => {
      if (!source) return;
      const byStatus = source.data?.byStatus ?? {};
      items.push({
        key, label, hint, path, query,
        status: source.status,
        count: source.status === 'ok' ? statuses.reduce((sum, s) => sum + (byStatus[s] ?? 0), 0) : null
      });
    };
    const fromTotal = (source: Live<number> | null, key: string, label: string, hint: string, path: string) => {
      if (!source) return;
      items.push({ key, label, hint, path, query: null, status: source.status, count: source.status === 'ok' ? source.data : null });
    };

    fromSummary(this.refundSummary(), 'refunds', 'Refunds pending approval', 'Waiting for an approver',
      '/refunds', ['pending_approval'], { status: 'pending_approval' });
    fromSummary(this.settlementSummary(), 'settlements', 'Settlements awaiting authorization', 'Pending or calculated batches',
      '/settlements', ['Pending', 'Calculated'], null);
    fromSummary(this.payoutSummary(), 'payoutsHeld', 'Payouts on hold', 'Compliance hold, awaiting release',
      '/payouts', ['pending_approval'], { status: 'pending_approval' });
    fromSummary(this.payoutSummary(), 'payoutsTransit', 'Payouts in transit', 'Provider outcome not confirmed yet',
      '/payouts', ['in_transit'], { status: 'in_transit' });
    fromTotal(this.openExceptions(), 'exceptions', 'Open financial exceptions', 'Discrepancies, unknown outcomes, held payouts',
      '/financial-exceptions');
    fromTotal(this.openDisputes(), 'disputes', 'Open disputes', 'Disputes and chargebacks', '/disputes');
    return items;
  });

  // ─── Recent Transactions Feed ─────────────────────────────────────────────
  readonly recentTxnList = computed<RecentRow[]>(() => {
    this.merchants.names(); // re-render once names resolve
    return (this.recentTxns()?.data ?? []).map(t => ({
      id: t.id,
      ref: t.providerReference || t.id.slice(0, 8).toUpperCase(),
      merchant: this.merchants.name(t.merchantId),
      method: t.provider ?? '—',
      amount: `${t.currency ?? 'ETB'} ${t.amount.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`,
      status: t.status,
      time: new Date(t.createdAtUtc).toLocaleString('en-GB', { day: '2-digit', month: 'short', hour: '2-digit', minute: '2-digit' })
    }));
  });

  readonly recentStatus = computed<'loading' | 'ok' | 'unavailable' | 'forbidden'>(() => {
    if (!this.canViewPayments) return 'forbidden';
    const live = this.recentTxns();
    return live ? live.status : 'loading';
  });

  ngOnInit(): void {
    this.refresh();
    interval(60_000)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => {
        if (document.visibilityState === 'visible') {
          this.refresh();
        }
      });
  }

  setRange(next: 7 | 30 | 'today'): void {
    this.range.set(next);
    this.refresh();
  }

  setChartMetric(metric: 'volume' | 'successRate'): void {
    this.chartMetric.set(metric);
  }

  onPointHover(p: ChartPoint | null): void {
    this.hoveredPoint.set(p);
  }

  refresh(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.get<DashboardOverview>('admin/dashboard').subscribe({
      next: r => {
        this.overview.set(r.data);
        this.loading.set(false);
        this.loadTrends(this.range() === 30 ? 30 : 7);
      },
      error: () => {
        // Interceptor already triggers popup notification
        this.loading.set(false);
      }
    });
    this.loadLive();
  }

  /** Reads made with the user's token. Each failure only marks its own tile unavailable. */
  private loadLive(): void {
    const total = (path: string, params: Record<string, string | number> = {}) =>
      () => this.api.get<PagedResult<unknown>>(path, { pageNumber: 1, pageSize: 1, ...params })
        .pipe(map(r => ({ ...r, data: r.data?.totalCount ?? 0 }) as ApiResponse<number>));

    forkJoin({
      refunds:     this.live(this.canViewPayments, () => this.api.get<AdminFinancialSummaryDto>('admin/refunds/summary')),
      settlements: this.live(this.canViewSettlements, () => this.api.get<AdminFinancialSummaryDto>('admin/settlements/summary')),
      payouts:     this.live(this.canViewSettlements, () => this.api.get<AdminFinancialSummaryDto>('admin/payouts/summary')),
      risk:        this.live(this.canViewPayments, () => this.api.get<AdminFinancialSummaryDto>('admin/risk/summary')),
      exceptions:  this.live(this.canViewPayments, total('admin/financial-exceptions')),
      disputes:    this.live(this.canViewPayments, total('admin/disputes', { status: 'open' })),
      approvals:   this.live(this.canViewApprovals, () => this.api.get<ApprovalSummaryDto>('admin/approvals/summary')),
      recent:      this.live(this.canViewPayments, () => this.api.get<AdminTransactionPage>('admin/transactions', {
                     pageNumber: 1, pageSize: 10, sortBy: 'createdAtUtc', sortDirection: 'desc'
                   }).pipe(map(r => ({ ...r, data: r.data?.items ?? [] }) as ApiResponse<AdminTransactionDto[]>)))
    }).subscribe(r => {
      this.refundSummary.set(r.refunds);
      this.settlementSummary.set(r.settlements);
      this.payoutSummary.set(r.payouts);
      this.riskSummary.set(r.risk);
      this.openExceptions.set(r.exceptions);
      this.openDisputes.set(r.disputes);
      this.approvalSummary.set(r.approvals);
      this.recentTxns.set(r.recent);
      this.liveLoaded.set(true);
      const ids = (r.recent?.data ?? []).map(t => t.merchantId);
      if (ids.length) this.merchants.load(ids).subscribe();
    });
  }

  private live<T>(allowed: boolean, request: () => Observable<ApiResponse<T>>): Observable<Live<T> | null> {
    if (!allowed) return of(null);
    return request().pipe(
      map(r => ({ status: 'ok', data: r.data ?? null }) as Live<T>),
      catchError(() => of({ status: 'unavailable', data: null } as Live<T>))
    );
  }

  /**
   * Today against yesterday from the trend series (Payment's UTC days). Blank when either day is
   * missing or yesterday is 0, so a percentage is never computed from nothing.
   */
  private dayOverDay(values: (number | null)[], mode: 'percent' | 'points'): { text: string; positive: boolean } | null {
    if (values.length < 2) return null;
    const today = values[values.length - 1];
    const yesterday = values[values.length - 2];
    if (today == null || yesterday == null) return null;
    if (mode === 'percent') {
      if (yesterday === 0) return null;
      const change = ((today - yesterday) / yesterday) * 100;
      return { text: `${change >= 0 ? '+' : ''}${change.toFixed(1)}% vs yesterday`, positive: change >= 0 };
    }
    const change = today - yesterday;
    return { text: `${change >= 0 ? '+' : ''}${change.toFixed(1)} pts vs yesterday`, positive: change >= 0 };
  }

  asOfLabel(): string {
    const raw = this.overview()?.asOf;
    const now = new Date();
    const d = raw ? new Date(raw) : now;
    return d.toLocaleString('en-GB', {
      day: '2-digit',
      month: 'short',
      hour: '2-digit',
      minute: '2-digit'
    });
  }

  private loadTrends(days: 7 | 30): void {
    this.api.get<DashboardTrends>('admin/dashboard/trends', { days }).subscribe({
      next: r => this.trends.set(r.data),
      error: () => this.trends.set(null)
    });
  }

  private formatCompactAmount(num: number): string {
    if (num >= 1_000_000) {
      return `${(num / 1_000_000).toFixed(1)}M`;
    }
    if (num >= 1_000) {
      return `${(num / 1_000).toFixed(0)}k`;
    }
    return num.toLocaleString();
  }

  private formatCurrency(num: number): string {
    return `ETB ${num.toLocaleString('en-US', { maximumFractionDigits: 0 })}`;
  }
}
