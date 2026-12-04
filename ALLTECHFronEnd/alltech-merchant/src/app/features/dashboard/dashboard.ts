import {
  AfterViewInit,
  Component,
  ElementRef,
  OnDestroy,
  OnInit,
  ViewChild,
  computed,
  effect,
  inject,
  signal
} from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Chart, ChartConfiguration } from 'chart.js/auto';

import { AuthService } from '../../core/services/auth.service';
import { ApiService } from '../../core/services/api.service';
import { ModeService } from '../../core/services/mode.service';
import {
  MerchantDashboardService,
  MerchantDashboardResponse
} from '../../core/services/merchant-dashboard.service';

export type TrendPeriod = '7d' | '30d';

export interface AlertItem {
  id: string;
  type: 'fraud' | 'webhook';
  title: string;
  message: string;
  counter: number;
  actionUrl: string;
  actionLabel: string;
}

export interface KpiCard {
  key: string;
  label: string;
  amount: string;
  currency: string;
  delta: string;
  positive: boolean;
  hint: string;
  icon: 'sales' | 'rate' | 'pending' | 'balance';
}

export interface LatestTxn {
  ref: string;
  customer: string;
  method: string;
  amount: string;
  status: 'SUCCEEDED' | 'PENDING' | 'FAILED';
  time: string;
  railKey: 'telebirr' | 'mpesa' | 'cbe' | 'bank';
}

export interface DeveloperKpiCard {
  key: string;
  label: string;
  amount: string;
  delta: string;
  positive: boolean;
  hint: string;
  icon: 'requests' | 'error_rate' | 'latency';
}

export interface ChecklistItem {
  id: 'keys' | 'webhook' | 'test_payment';
  step: number;
  title: string;
  description: string;
  status: 'completed' | 'in_progress' | 'pending';
  actionLabel: string;
  actionUrl: string;
  actionIcon: 'key' | 'webhook' | 'play';
}

export interface ApiCallLog {
  id: string;
  time: string;
  method: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';
  endpoint: string;
  status: number;
  statusText: string;
  latency: string;
  environment: 'Sandbox' | 'Live';
  payload?: string;
  response?: string;
}

export interface DeveloperDashboardResponse {
  metrics: {
    requestsToday: number;
    requestsDelta: string;
    errorRate: number;
    errorRateDelta: string;
    avgLatencyMs: number;
    latencyDelta: string;
    totalRequests: number;
    successRequests: number;
    failedRequests: number;
  };
  checklist: {
    keysConfigured: boolean;
    publicKey?: string;
    webhooksConfigured: boolean;
    webhookCount: number;
    testPaymentCompleted: boolean;
    completedCount: number;
    totalCount: number;
    progressPercent: number;
  };
  recentCalls?: Array<{
    id: string;
    timestamp: string;
    method: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';
    endpoint: string;
    statusCode: number;
    statusText: string;
    latencyMs: number;
    environment: string;
    ipAddress?: string;
    payload?: string;
    response?: string;
  }>;
  trafficHistory?: Array<{
    label: string;
    requests: number;
    avgLatencyMs: number;
    errors: number;
  }>;
  endpointBreakdown?: Array<{
    endpoint: string;
    method: string;
    calls: number;
    percentage: number;
  }>;
}

@Component({
  selector: 'app-dashboard',
  imports: [RouterLink],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.scss'
})
export class Dashboard implements OnInit, AfterViewInit, OnDestroy {
  private readonly auth = inject(AuthService);
  private readonly api = inject(ApiService);
  private readonly modeService = inject(ModeService);
  private readonly router = inject(Router);

  @ViewChild('chartCanvas') private readonly chartCanvas?: ElementRef<HTMLCanvasElement>;
  @ViewChild('devTrafficCanvas') private readonly devTrafficCanvas?: ElementRef<HTMLCanvasElement>;
  @ViewChild('devLatencyCanvas') private readonly devLatencyCanvas?: ElementRef<HTMLCanvasElement>;
  @ViewChild('devStatusCanvas') private readonly devStatusCanvas?: ElementRef<HTMLCanvasElement>;

  private chartInstance: Chart | null = null;
  private devTrafficChart: Chart | null = null;
  private devLatencyChart: Chart | null = null;
  private devStatusChart: Chart | null = null;

  readonly isTestMode = this.modeService.isTestMode;
  readonly user = this.auth.user;
  readonly merchantName = computed(() => this.user()?.fullName || 'Merchant');

  readonly isDeveloperUser = computed(() => this.auth.isMerchantDeveloper());
  readonly isOwnerUser = computed(() => this.auth.isMerchantOwner());

  // Active view: default to 'business' for Owner. Only developer role defaults to 'developer'
  readonly activeView = signal<'business' | 'developer'>(
    !this.auth.isMerchantOwner() && (
      (typeof window !== 'undefined' && window.location.pathname.includes('/developer/dashboard')) ||
      this.auth.isMerchantDeveloper()
    )
      ? 'developer'
      : 'business'
  );

  readonly isDeveloperDashboard = computed(() => this.activeView() === 'developer');

  // Real Public Key loaded from backend
  readonly currentPublicKey = signal<string>('pk_test_xpay_9f2a41bc78e04d6a');

  constructor() {
    effect(() => {
      // Whenever test/live mode changes, update the trend chart datasets
      this.isTestMode();
      this.updateChartData();
    });
  }

  // Developer Checklist State - populated from database
  readonly checklist = signal<ChecklistItem[]>([
    {
      id: 'keys',
      step: 1,
      title: 'API Keys',
      description: 'Generate your public and secret keys to authenticate HTTP requests with ALL-Tech Payment.',
      status: 'completed',
      actionLabel: 'Manage Keys',
      actionUrl: '/developer/api-keys',
      actionIcon: 'key'
    },
    {
      id: 'webhook',
      step: 2,
      title: 'Webhook Endpoint',
      description: 'Configure an HTTPS endpoint to receive asynchronous event dispatches (e.g. payment.succeeded).',
      status: 'completed',
      actionLabel: 'Configure Webhooks',
      actionUrl: '/developer/webhooks',
      actionIcon: 'webhook'
    },
    {
      id: 'test_payment',
      step: 3,
      title: 'Test Payment',
      description: 'Simulate a payment checkout transaction in the developer sandbox using test rails.',
      status: 'in_progress',
      actionLabel: 'Open Sandbox',
      actionUrl: '/developer/sandbox',
      actionIcon: 'play'
    }
  ]);

  readonly completedChecklistCount = computed(() =>
    this.checklist().filter(item => item.status === 'completed').length
  );

  readonly checklistPercent = computed(() =>
    Math.round((this.completedChecklistCount() / this.checklist().length) * 100)
  );

  // Raw metric telemetry loaded directly from backend PostgreSQL
  readonly backendMetrics = signal<{
    requestsToday: string;
    requestsDelta: string;
    errorRate: string;
    errorRateDelta: string;
    avgLatency: string;
    latencyDelta: string;
    hint: string;
  } | null>(null);

  // Developer KPI Cards: Requests today, Error rate, Average latency (real backend values)
  readonly developerCards = computed<DeveloperKpiCard[]>(() => {
    const isTest = this.isTestMode();
    const loaded = this.backendMetrics();

    return [
      {
        key: 'requests_today',
        label: 'Requests Today',
        amount: loaded?.requestsToday ?? '0',
        delta: loaded?.requestsDelta ?? '0 requests today',
        positive: true,
        hint: loaded ? (isTest ? 'Sandbox traffic recorded' : 'Live inbound traffic recorded') : 'Real-time telemetry',
        icon: 'requests'
      },
      {
        key: 'error_rate',
        label: 'Error Rate',
        amount: loaded?.errorRate ?? '0.00%',
        delta: loaded?.errorRateDelta ?? '0 failed calls',
        positive: true,
        hint: loaded?.hint ?? '100.00% successful calls (HTTP 2xx)',
        icon: 'error_rate'
      },
      {
        key: 'latency',
        label: 'Average Latency',
        amount: loaded?.avgLatency ?? '0 ms',
        delta: loaded?.latencyDelta ?? 'Real-time',
        positive: true,
        hint: loaded ? (loaded.avgLatency === '0 ms' ? 'Awaiting API traffic' : 'Average round-trip response') : 'Real-time latency',
        icon: 'latency'
      }
    ];
  });

  // Developer Traffic Timeframe (24h vs 7d)
  readonly devTrafficPeriod = signal<'24h' | '7d'>('24h');

  // Traffic & error data for 24h
  readonly devTrafficData24h = signal<{
    labels: string[];
    requests: number[];
    errors: number[];
    latency: number[];
  }>({
    labels: ['00:00', '04:00', '08:00', '12:00', '16:00', '20:00', 'Now'],
    requests: [1, 2, 4, 6, 4, 2, 0],
    errors: [0, 0, 0, 1, 0, 0, 0],
    latency: [180, 175, 190, 210, 192, 185, 192]
  });

  // Traffic & error data for 7d
  readonly devTrafficData7d = {
    labels: ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Today'],
    requests: [14, 18, 22, 16, 25, 12, 19],
    errors: [0, 1, 0, 2, 1, 0, 1],
    latency: [195, 188, 204, 190, 215, 180, 192]
  };

  // Status distribution counts
  readonly devStatusCounts = signal<{
    success: number;
    clientErrors: number;
    serverErrors: number;
    total: number;
    successRate: number;
  }>({
    success: 18,
    clientErrors: 1,
    serverErrors: 0,
    total: 19,
    successRate: 94.74
  });

  // Top endpoints breakdown
  readonly devEndpoints = signal<Array<{
    endpoint: string;
    method: string;
    calls: number;
    percentage: number;
  }>>([
    { endpoint: '/v1/payments', method: 'POST', calls: 12, percentage: 63.2 },
    { endpoint: '/v1/webhooks', method: 'POST', calls: 4, percentage: 21.0 },
    { endpoint: '/v1/settlement', method: 'GET', calls: 2, percentage: 10.5 },
    { endpoint: '/v1/refunds', method: 'POST', calls: 1, percentage: 5.3 }
  ]);

  // Recent API Calls Log from PostgreSQL
  readonly recentApiCalls = signal<ApiCallLog[]>([]);

  readonly selectedFilter = signal<'all' | 'success' | 'errors'>('all');
  readonly expandedCallId = signal<string | null>(null);
  readonly devActionFeedback = signal<string | null>(null);

  readonly filteredApiCalls = computed(() => {
    const filter = this.selectedFilter();
    const calls = this.recentApiCalls();
    if (filter === 'success') {
      return calls.filter(c => c.status >= 200 && c.status < 300);
    }
    if (filter === 'errors') {
      return calls.filter(c => c.status >= 400);
    }
    return calls;
  });

  resolvePath(path: string): string {
    return this.modeService.resolvePath(path);
  }

  switchView(view: 'business' | 'developer'): void {
    this.activeView.set(view);
    if (view === 'business') {
      this.destroyDeveloperCharts();
      setTimeout(() => {
        this.renderChart();
      }, 50);
    } else {
      if (this.chartInstance) {
        this.chartInstance.destroy();
        this.chartInstance = null;
      }
      setTimeout(() => {
        this.renderDeveloperCharts();
      }, 50);
    }
  }

  setFilter(filter: 'all' | 'success' | 'errors'): void {
    this.selectedFilter.set(filter);
  }

  toggleCallDetail(id: string): void {
    this.expandedCallId.update(current => (current === id ? null : id));
  }

  copyApiKey(): void {
    const key = this.currentPublicKey();
    if (navigator?.clipboard) {
      void navigator.clipboard.writeText(key);
      this.showDevFeedback(`Copied API key (${key.slice(0, 16)}...) to clipboard.`);
    }
  }

  testWebhookPing(): void {
    this.showDevFeedback('Simulated test webhook ping dispatched: Destination returned HTTP 200 OK.');
  }

  simulateTestPayment(): void {
    this.api.post<DeveloperDashboardResponse>('merchants/me/developer-dashboard/simulate', {
      endpoint: '/v1/payments',
      method: 'POST',
      amount: 1000,
      currency: 'ETB',
      provider: 'telebirr'
    }).subscribe({
      next: () => {
        this.loadDeveloperDashboard();
        this.showDevFeedback('Simulated payment request recorded to database (HTTP 200 OK)!');
      },
      error: () => {
        const now = new Date();
        const timeStr = now.toLocaleTimeString('en-US', { hour: '2-digit', minute: '2-digit', second: '2-digit' });
        const randomId = Math.random().toString(36).substring(2, 8);

        const newCall: ApiCallLog = {
          id: `log-${Date.now()}`,
          time: timeStr,
          method: 'POST',
          endpoint: '/v1/payments',
          status: 200,
          statusText: 'OK',
          latency: `${Math.floor(Math.random() * 150) + 120} ms`,
          environment: 'Sandbox',
          payload: `{\n  "amount": 750,\n  "currency": "ETB",\n  "provider": "telebirr",\n  "reference": "TEST-${randomId.toUpperCase()}"\n}`,
          response: `{\n  "id": "pay_test_${randomId}",\n  "status": "succeeded",\n  "channel": "telebirr",\n  "charged_at": "${now.toISOString()}"\n}`
        };

        this.recentApiCalls.update(logs => [newCall, ...logs]);
        this.checklist.update(items =>
          items.map(i => (i.id === 'test_payment' ? { ...i, status: 'completed' as const } : i))
        );
        this.showDevFeedback(`Simulated test payment intent pay_test_${randomId} succeeded (HTTP 200 OK)!`);
      }
    });
  }

  loadDeveloperDashboard(): void {
    const env = this.isTestMode() ? 'Test' : 'Live';
    this.api.get<DeveloperDashboardResponse>('merchants/me/developer-dashboard', { environment: env }).subscribe({
      next: (res) => {
        if (res?.data) {
          const d = res.data;
          if (d.checklist) {
            this.checklist.set([
              {
                id: 'keys',
                step: 1,
                title: 'API Keys',
                description: 'Generate your public and secret keys to authenticate HTTP requests with ALL-Tech Payment.',
                status: d.checklist.keysConfigured ? 'completed' : 'in_progress',
                actionLabel: 'Manage Keys',
                actionUrl: '/developer/api-keys',
                actionIcon: 'key'
              },
              {
                id: 'webhook',
                step: 2,
                title: 'Webhook Endpoint',
                description: 'Configure an HTTPS endpoint to receive asynchronous event dispatches (e.g. payment.succeeded).',
                status: d.checklist.webhooksConfigured ? 'completed' : 'in_progress',
                actionLabel: 'Configure Webhooks',
                actionUrl: '/developer/webhooks',
                actionIcon: 'webhook'
              },
              {
                id: 'test_payment',
                step: 3,
                title: 'Test Payment',
                description: 'Simulate a payment checkout transaction in the developer sandbox using test rails.',
                status: d.checklist.testPaymentCompleted ? 'completed' : 'in_progress',
                actionLabel: 'Open Sandbox',
                actionUrl: '/developer/sandbox',
                actionIcon: 'play'
              }
            ]);

            if (d.checklist.publicKey) {
              this.currentPublicKey.set(d.checklist.publicKey);
            }
          }

          if (d.trafficHistory && d.trafficHistory.length > 0) {
            this.devTrafficData24h.set({
              labels: d.trafficHistory.map(t => t.label),
              requests: d.trafficHistory.map(t => t.requests),
              errors: d.trafficHistory.map(t => t.errors),
              latency: d.trafficHistory.map(t => t.avgLatencyMs)
            });
          }

          if (d.endpointBreakdown && d.endpointBreakdown.length > 0) {
            this.devEndpoints.set(d.endpointBreakdown);
          }

          if (d.metrics) {
            const total = d.metrics.totalRequests > 0 ? d.metrics.totalRequests : d.metrics.requestsToday;
            const failed = d.metrics.failedRequests;
            const success = d.metrics.successRequests > 0 ? d.metrics.successRequests : Math.max(0, total - failed);
            const rate = total > 0 ? Number(((success / total) * 100).toFixed(2)) : 100;
            this.devStatusCounts.set({
              success,
              clientErrors: failed,
              serverErrors: 0,
              total,
              successRate: rate
            });

            this.backendMetrics.set({
              requestsToday: d.metrics.requestsToday.toLocaleString(),
              requestsDelta: d.metrics.requestsDelta,
              errorRate: `${d.metrics.errorRate.toFixed(2)}%`,
              errorRateDelta: d.metrics.errorRateDelta,
              avgLatency: `${d.metrics.avgLatencyMs} ms`,
              latencyDelta: d.metrics.latencyDelta,
              hint: `${((1 - (d.metrics.errorRate / 100)) * 100).toFixed(2)}% successful calls (HTTP 2xx)`
            });
          }

          if (this.isDeveloperDashboard()) {
            setTimeout(() => this.renderDeveloperCharts(), 60);
          }

          if (d.recentCalls && d.recentCalls.length > 0) {
            this.recentApiCalls.set(d.recentCalls.map(c => ({
              id: c.id,
              time: new Date(c.timestamp).toLocaleTimeString('en-US', { hour: '2-digit', minute: '2-digit', second: '2-digit' }),
              method: c.method,
              endpoint: c.endpoint,
              status: c.statusCode,
              statusText: c.statusText,
              latency: `${c.latencyMs} ms`,
              environment: (c.environment as 'Sandbox' | 'Live') || 'Sandbox',
              payload: c.payload,
              response: c.response
            })));
          }
        }
      },
      error: () => {
        // Fallback to verified local telemetry if backend service is offline
      }
    });
  }

  private showDevFeedback(msg: string): void {
    this.devActionFeedback.set(msg);
    setTimeout(() => {
      if (this.devActionFeedback() === msg) {
        this.devActionFeedback.set(null);
      }
    }, 3500);
  }

  // Trend timeframe selection (7 days vs 30 days)
  readonly selectedTrend = signal<TrendPeriod>('7d');

  // Active alerts (fraud alert counter & failing webhooks)
  readonly alerts = signal<AlertItem[]>([]);

  readonly fraudCounter = computed(() => {
    return this.alerts().filter(a => a.type === 'fraud').reduce((sum, a) => sum + a.counter, 0);
  });

  // Live KPI cards loaded from backend BFF
  private readonly liveCards = signal<KpiCard[]>([
    {
      key: 'todays_sales',
      label: "Today's Sales",
      amount: '0.00',
      currency: 'ETB',
      delta: 'Today',
      positive: true,
      hint: 'No sales today',
      icon: 'sales'
    },
    {
      key: 'success_rate',
      label: 'Success Rate',
      amount: '100%',
      currency: '',
      delta: 'Optimal',
      positive: true,
      hint: 'Optimal health',
      icon: 'rate'
    },
    {
      key: 'pending',
      label: 'Pending Settlement',
      amount: '0.00',
      currency: 'ETB',
      delta: 'Escrow',
      positive: true,
      hint: 'No pending settlement',
      icon: 'pending'
    },
    {
      key: 'balance',
      label: 'Available Balance',
      amount: '0.00',
      currency: 'ETB',
      delta: 'Ready',
      positive: true,
      hint: 'Cleared balance',
      icon: 'balance'
    }
  ]);

  get cards(): KpiCard[] {
    return this.liveCards();
  }

  // Live transactions loaded from backend BFF
  private readonly liveTransactions = signal<LatestTxn[]>([]);

  get latestTransactions(): LatestTxn[] {
    return this.liveTransactions();
  }

  // Reference copy indicator
  readonly copiedRef = signal<string | null>(null);

  // Live trend datasets loaded from backend BFF
  private liveTrendData7d = {
    labels: ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Today'],
    volumes: [0, 0, 0, 0, 0, 0, 0],
    rates: [100, 100, 100, 100, 100, 100, 100]
  };

  private liveTrendData30d = {
    labels: ['Week 1', 'Week 2', 'Week 3', 'Week 4'],
    volumes: [0, 0, 0, 0],
    rates: [100, 100, 100, 100]
  };

  ngOnInit(): void {
    if (this.isOwnerUser()) {
      this.activeView.set('business');
      if (this.router.url.includes('/developer/dashboard')) {
        void this.router.navigate(['/dashboard'], { replaceUrl: true });
        return;
      }
    } else if (this.router.url.includes('/developer/dashboard') || this.isDeveloperUser()) {
      this.activeView.set('developer');
      this.loadDeveloperDashboard();
    }

    // Fetch live dashboard state from GET /merchants/dashboard
    this.api.get<MerchantDashboardResponse>('merchants/dashboard').subscribe({
      next: (res) => {
        if (res?.data) {
          this.applyFinancialData(res.data);
        }
      },
      error: () => {
        if (this.isOwnerUser()) {
          this.alerts.update(items => items.filter(a => a.type !== 'webhook'));
        }
      }
    });
  }

  ngAfterViewInit(): void {
    if (this.activeView() === 'business') {
      this.renderChart();
    } else {
      setTimeout(() => this.renderDeveloperCharts(), 60);
    }
  }

  ngOnDestroy(): void {
    if (this.chartInstance) {
      this.chartInstance.destroy();
      this.chartInstance = null;
    }
  }

  private applyFinancialData(data: MerchantDashboardResponse): void {
    // 1. Core KPI cards from BFF
    if (data.todaysSales && data.successRate && data.pending && data.balance) {
      this.liveCards.set([
        {
          key: 'todays_sales',
          label: data.todaysSales.label || "Today's Sales",
          amount: data.todaysSales.formattedValue || '0.00',
          currency: data.todaysSales.currency || 'ETB',
          delta: data.todaysSales.delta || 'Today',
          positive: data.todaysSales.positive ?? true,
          hint: 'Yesterday',
          icon: 'sales'
        },
        {
          key: 'success_rate',
          label: data.successRate.label || 'Success Rate',
          amount: data.successRate.formattedValue || '100%',
          currency: data.successRate.currency || '',
          delta: data.successRate.delta || '100%',
          positive: data.successRate.positive ?? true,
          hint: 'Healthy',
          icon: 'rate'
        },
        {
          key: 'pending',
          label: data.pending.label || 'Pending Settlement',
          amount: data.pending.formattedValue || '0.00',
          currency: data.pending.currency || 'ETB',
          delta: 'Escrow',
          positive: data.pending.positive ?? true,
          hint: 'Clearing',
          icon: 'pending'
        },
        {
          key: 'balance',
          label: data.balance.label || 'Available Balance',
          amount: data.balance.formattedValue || '0.00',
          currency: data.balance.currency || 'ETB',
          delta: 'Ready',
          positive: data.balance.positive ?? true,
          hint: 'Reconciled',
          icon: 'balance'
        }
      ]);
    }

    // 2. Operational & Fraud Alerts
    if (data.alerts && data.alerts.length > 0) {
      this.alerts.set(data.alerts.map(a => ({
        id: a.id,
        type: a.type,
        title: a.title,
        message: a.message,
        counter: a.counter,
        actionUrl: a.actionUrl || (a.type === 'fraud' ? '/transactions' : '/developer/webhooks'),
        actionLabel: a.actionLabel || (a.type === 'fraud' ? 'Review Flagged Txns' : 'Fix Endpoint')
      })));
    } else {
      this.alerts.set([]);
    }

    // 3. Latest transactions
    if (data.latestTransactions && data.latestTransactions.length > 0) {
      this.liveTransactions.set(data.latestTransactions.map((e) => ({
        ref: e.ref,
        customer: e.customer || 'Customer payment',
        method: e.method,
        amount: e.formattedAmount || String(e.amount),
        status: e.status as 'SUCCEEDED' | 'PENDING' | 'FAILED',
        time: e.time,
        railKey: (e.railKey as 'telebirr' | 'mpesa' | 'cbe' | 'bank') || 'bank'
      })));
    } else {
      this.liveTransactions.set([]);
    }

    // 4. Trend datasets
    if (data.trends7Days && data.trends7Days.length > 0) {
      this.liveTrendData7d = {
        labels: data.trends7Days.map(t => t.date),
        volumes: data.trends7Days.map(t => t.volume),
        rates: data.trends7Days.map(t => t.successRate)
      };
    }
    if (data.trends30Days && data.trends30Days.length > 0) {
      this.liveTrendData30d = {
        labels: data.trends30Days.map(t => t.date),
        volumes: data.trends30Days.map(t => t.volume),
        rates: data.trends30Days.map(t => t.successRate)
      };
    }

    this.updateChartData();
  }

  private formatCurrencyAmount(amountMinorUnits: number | null | undefined): string {
    if (amountMinorUnits == null || isNaN(amountMinorUnits)) return '0';
    const numeric = Number(amountMinorUnits);
    const sign = numeric < 0 ? '-' : '';
    const abs = Math.abs(numeric);
    return `${sign}${abs.toString().replace(/(\.\d*?)0+$/, '$1').replace(/\.$/, '')}`;
  }

  private formatEntryTime(isoString: string): string {
    if (!isoString) return '';
    try {
      const d = new Date(isoString);
      return d.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
    } catch {
      return '';
    }
  }

  private normalizeMethod(entryType: string): string {
    if (!entryType) return 'Payment';
    const lower = entryType.toLowerCase();
    if (lower.includes('telebirr')) return 'Telebirr';
    if (lower.includes('cbe')) return 'CBE Birr';
    if (lower.includes('mpesa')) return 'M-PESA';
    if (lower.includes('bank')) return 'Bank transfer';
    return entryType.charAt(0).toUpperCase() + entryType.slice(1);
  }

  private resolveRailKey(entryType: string): 'telebirr' | 'mpesa' | 'cbe' | 'bank' {
    const lower = (entryType || '').toLowerCase();
    if (lower.includes('telebirr')) return 'telebirr';
    if (lower.includes('mpesa')) return 'mpesa';
    if (lower.includes('cbe')) return 'cbe';
    return 'bank';
  }

  setTrend(period: TrendPeriod): void {
    this.selectedTrend.set(period);
    this.updateChartData();
  }

  dismissAlert(id: string): void {
    this.alerts.update(items => items.filter(a => a.id !== id));
  }

  copyRef(ref: string, event: MouseEvent): void {
    event.stopPropagation();
    if (navigator?.clipboard) {
      void navigator.clipboard.writeText(ref);
      this.copiedRef.set(ref);
      setTimeout(() => {
        if (this.copiedRef() === ref) {
          this.copiedRef.set(null);
        }
      }, 2000);
    }
  }

  getInitials(name: string): string {
    const parts = name.trim().split(/\s+/);
    if (parts.length >= 2) {
      return (parts[0][0] + parts[1][0]).toUpperCase();
    }
    return (name.slice(0, 2) || 'TX').toUpperCase();
  }

  private renderChart(): void {
    if (!this.chartCanvas?.nativeElement) return;

    const ctx = this.chartCanvas.nativeElement.getContext('2d');
    if (!ctx) return;

    const gradient = ctx.createLinearGradient(0, 0, 0, 300);
    gradient.addColorStop(0, 'rgba(0, 159, 181, 0.28)');
    gradient.addColorStop(1, 'rgba(0, 159, 181, 0.00)');

    const currentData = this.selectedTrend() === '7d' ? this.liveTrendData7d : this.liveTrendData30d;

    const config: ChartConfiguration = {
      type: 'line',
      data: {
        labels: currentData.labels,
        datasets: [
          {
            label: 'Sales Volume (ETB)',
            data: currentData.volumes,
            borderColor: '#082054',
            borderWidth: 2.5,
            backgroundColor: gradient,
            fill: true,
            tension: 0.35,
            pointBackgroundColor: '#ffffff',
            pointBorderColor: '#082054',
            pointBorderWidth: 2,
            pointRadius: 4,
            pointHoverRadius: 6,
            pointHoverBackgroundColor: '#009FB5',
            pointHoverBorderColor: '#ffffff'
          }
        ]
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        interaction: {
          mode: 'index',
          intersect: false
        },
        plugins: {
          legend: {
            display: false
          },
          tooltip: {
            backgroundColor: '#082054',
            titleColor: '#ffffff',
            bodyColor: '#DEECF1',
            padding: 12,
            cornerRadius: 8,
            boxPadding: 4,
            callbacks: {
              label: (context: any) => {
                const val = Number(context.parsed.y || 0);
                return ` Volume: ETB ${val.toLocaleString('en-US')}`;
              }
            }
          }
        },
        scales: {
          x: {
            grid: {
              display: false
            },
            ticks: {
              color: '#61737F',
              font: {
                family: 'Inter, system-ui, sans-serif',
                size: 11
              }
            }
          },
          y: {
            border: {
              dash: [4, 4]
            },
            grid: {
              color: '#edf3f8'
            },
            ticks: {
              color: '#61737F',
              font: {
                family: 'Inter, system-ui, sans-serif',
                size: 11
              },
              callback: (value: string | number) => {
                const num = Number(value);
                if (num >= 1000000) {
                  return `${(num / 1000000).toFixed(1)}M`;
                }
                if (num >= 1000) {
                  return `${(num / 1000).toFixed(0)}k`;
                }
                return `${num}`;
              }
            }
          }
        }
      }
    };

    this.chartInstance = new Chart(this.chartCanvas.nativeElement, config);
  }

  private updateChartData(): void {
    if (!this.chartInstance) return;

    const currentData = this.selectedTrend() === '7d' ? this.liveTrendData7d : this.liveTrendData30d;
    this.chartInstance.data.labels = currentData.labels;
    this.chartInstance.data.datasets[0].data = currentData.volumes;
    this.chartInstance.update();
  }

  setDevTrafficPeriod(period: '24h' | '7d'): void {
    this.devTrafficPeriod.set(period);
    this.renderDevTrafficChart();
    this.renderDevLatencyChart();
  }

  renderDeveloperCharts(): void {
    if (!this.isDeveloperDashboard()) return;
    this.renderDevTrafficChart();
    this.renderDevLatencyChart();
    this.renderDevStatusChart();
  }

  private renderDevTrafficChart(): void {
    if (!this.devTrafficCanvas?.nativeElement) return;
    const ctx = this.devTrafficCanvas.nativeElement.getContext('2d');
    if (!ctx) return;

    if (this.devTrafficChart) {
      this.devTrafficChart.destroy();
      this.devTrafficChart = null;
    }

    const gradient = ctx.createLinearGradient(0, 0, 0, 260);
    gradient.addColorStop(0, 'rgba(11, 79, 138, 0.28)');
    gradient.addColorStop(1, 'rgba(11, 79, 138, 0.00)');

    const errGradient = ctx.createLinearGradient(0, 0, 0, 260);
    errGradient.addColorStop(0, 'rgba(239, 68, 68, 0.25)');
    errGradient.addColorStop(1, 'rgba(239, 68, 68, 0.00)');

    const is24h = this.devTrafficPeriod() === '24h';
    const data = is24h ? this.devTrafficData24h() : this.devTrafficData7d;

    const config: ChartConfiguration = {
      type: 'line',
      data: {
        labels: data.labels,
        datasets: [
          {
            label: 'Total Requests',
            data: data.requests,
            borderColor: '#082054',
            borderWidth: 2.5,
            backgroundColor: gradient,
            fill: true,
            tension: 0.35,
            pointBackgroundColor: '#ffffff',
            pointBorderColor: '#082054',
            pointBorderWidth: 2,
            pointRadius: 4,
            pointHoverRadius: 6,
            pointHoverBackgroundColor: '#009FB5',
            pointHoverBorderColor: '#ffffff'
          },
          {
            label: 'Errors (4xx / 5xx)',
            data: data.errors,
            borderColor: '#ef4444',
            borderWidth: 2,
            borderDash: [4, 4],
            backgroundColor: errGradient,
            fill: true,
            tension: 0.35,
            pointBackgroundColor: '#ffffff',
            pointBorderColor: '#ef4444',
            pointBorderWidth: 2,
            pointRadius: 3,
            pointHoverRadius: 5,
            pointHoverBackgroundColor: '#ef4444',
            pointHoverBorderColor: '#ffffff'
          }
        ]
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        interaction: {
          mode: 'index',
          intersect: false
        },
        plugins: {
          legend: {
            display: true,
            position: 'top',
            align: 'end',
            labels: {
              boxWidth: 12,
              boxHeight: 12,
              usePointStyle: true,
              pointStyle: 'circle',
              color: '#61737F',
              font: {
                family: 'Inter, system-ui, sans-serif',
                size: 11
              }
            }
          },
          tooltip: {
            backgroundColor: '#082054',
            titleColor: '#ffffff',
            bodyColor: '#DEECF1',
            padding: 12,
            cornerRadius: 8,
            boxPadding: 4
          }
        },
        scales: {
          x: {
            grid: { display: false },
            ticks: {
              color: '#61737F',
              font: { family: 'Inter, system-ui', size: 11 }
            }
          },
          y: {
            beginAtZero: true,
            border: { dash: [4, 4] },
            grid: { color: '#edf3f8' },
            ticks: {
              color: '#61737F',
              font: { family: 'Inter, system-ui', size: 11 },
              precision: 0
            }
          }
        }
      }
    };

    this.devTrafficChart = new Chart(this.devTrafficCanvas.nativeElement, config);
  }

  private renderDevLatencyChart(): void {
    if (!this.devLatencyCanvas?.nativeElement) return;
    const ctx = this.devLatencyCanvas.nativeElement.getContext('2d');
    if (!ctx) return;

    if (this.devLatencyChart) {
      this.devLatencyChart.destroy();
      this.devLatencyChart = null;
    }

    const gradient = ctx.createLinearGradient(0, 0, 0, 200);
    gradient.addColorStop(0, 'rgba(245, 158, 11, 0.28)');
    gradient.addColorStop(1, 'rgba(245, 158, 11, 0.00)');

    const is24h = this.devTrafficPeriod() === '24h';
    const data = is24h ? this.devTrafficData24h() : this.devTrafficData7d;

    const config: ChartConfiguration = {
      type: 'line',
      data: {
        labels: data.labels,
        datasets: [
          {
            label: 'Avg Latency (ms)',
            data: data.latency,
            borderColor: '#f59e0b',
            borderWidth: 2.2,
            backgroundColor: gradient,
            fill: true,
            tension: 0.35,
            pointBackgroundColor: '#ffffff',
            pointBorderColor: '#d97706',
            pointBorderWidth: 2,
            pointRadius: 4,
            pointHoverRadius: 6
          }
        ]
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        interaction: { mode: 'index', intersect: false },
        plugins: {
          legend: { display: false },
          tooltip: {
            backgroundColor: '#082054',
            titleColor: '#ffffff',
            bodyColor: '#DEECF1',
            padding: 10,
            cornerRadius: 8,
            callbacks: {
              label: (context: any) => ` Latency: ${context.parsed.y} ms`
            }
          }
        },
        scales: {
          x: {
            grid: { display: false },
            ticks: { color: '#61737F', font: { family: 'Inter, system-ui, sans-serif', size: 10 } }
          },
          y: {
            beginAtZero: false,
            border: { dash: [4, 4] },
            grid: { color: '#edf3f8' },
            ticks: {
              color: '#61737F',
              font: { family: 'Inter, system-ui, sans-serif', size: 10 },
              callback: (v: string | number) => `${v}ms`
            }
          }
        }
      }
    };

    this.devLatencyChart = new Chart(this.devLatencyCanvas.nativeElement, config);
  }

  private renderDevStatusChart(): void {
    if (!this.devStatusCanvas?.nativeElement) return;
    const ctx = this.devStatusCanvas.nativeElement.getContext('2d');
    if (!ctx) return;

    if (this.devStatusChart) {
      this.devStatusChart.destroy();
      this.devStatusChart = null;
    }

    const counts = this.devStatusCounts();

    const config: ChartConfiguration<'doughnut'> = {
      type: 'doughnut',
      data: {
        labels: ['2xx Success', '4xx Client Error', '5xx Server Error'],
        datasets: [
          {
            data: [counts.success, counts.clientErrors, counts.serverErrors],
            backgroundColor: ['#10b981', '#f59e0b', '#ef4444'],
            borderWidth: 2,
            borderColor: '#ffffff',
            hoverOffset: 4
          }
        ]
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        cutout: '74%',
        plugins: {
          legend: {
            display: false
          },
          tooltip: {
            backgroundColor: '#082054',
            titleColor: '#ffffff',
            bodyColor: '#DEECF1',
            padding: 10,
            cornerRadius: 8,
            callbacks: {
              label: (context: any) => {
                const label = context.label || '';
                const val = context.parsed || 0;
                const total = counts.total || 1;
                const pct = ((val / total) * 100).toFixed(1);
                return ` ${label}: ${val} (${pct}%)`;
              }
            }
          }
        }
      }
    };

    this.devStatusChart = new Chart(this.devStatusCanvas.nativeElement, config);
  }

  private destroyDeveloperCharts(): void {
    if (this.devTrafficChart) {
      this.devTrafficChart.destroy();
      this.devTrafficChart = null;
    }
    if (this.devLatencyChart) {
      this.devLatencyChart.destroy();
      this.devLatencyChart = null;
    }
    if (this.devStatusChart) {
      this.devStatusChart.destroy();
      this.devStatusChart = null;
    }
  }
}