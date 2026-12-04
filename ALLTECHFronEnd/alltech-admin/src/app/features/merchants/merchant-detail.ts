import { Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule, DecimalPipe, Location, TitleCasePipe } from '@angular/common';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { MerchantNameCache } from '../../core/services/merchant-names.service';
import { MerchantStateService } from './merchant-state.service';
import { MerchantDocumentViewer } from './merchant-document-viewer.service';
import {
  AdminMerchantProfileDto,
  AdminMerchantReviewDetailDto,
  AdminMerchantDocumentDto,
  AdminMerchantOpsUserDto,
  AdminAuditLogDto,
  MerchantIntegrationDto,
  MerchantStatus,
  MerchantKybState,
  MerchantDocumentStatus,
  DocumentVerificationVerdict,
  MerchantAdminAction
} from '../../shared/models/admin';
import {
  MerchantLedgerBalanceDto,
  LedgerEntrySummaryDto,
  MerchantFinancialSummaryDto,
  PaymentRefundDto,
  PaymentPayoutDto,
  PaymentRiskRuleDto,
  VelocityCounterDto,
  ReconciliationStatementDto,
  ReconciliationItemDto,
  AdminTransactionDto,
  AdminTransactionPage
} from '../../shared/models/payment';
import { PagedResult } from '../../shared/models/identity';
import { OwnerUnavailable } from '../../shared/components/owner-unavailable/owner-unavailable';
import { TRANSACTION_STATUSES } from '../transactions/transactions';
import { deriveKybState, KYB_UNDER_REVIEW_APPROVAL_MESSAGE } from './merchant-kyb';
import {
  canApproveApplication,
  canRejectApplication,
  canRequestInformation,
  canStartReview,
  defaultApprovalReason,
  isReapproval
} from './merchant-transitions';

const API = 'admin/merchants';

export interface TabDefinition {
  id: string;
  label: string;
  icon: string;
}

@Component({
  selector: 'app-merchant-detail',
  standalone: true,
  imports: [CommonModule, DecimalPipe, OwnerUnavailable],
  templateUrl: './merchant-detail.html',
  styleUrl: './merchant-detail.scss'
})
export class MerchantDetail implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);
  private readonly documentViewer = inject(MerchantDocumentViewer);
  private readonly merchantNames = inject(MerchantNameCache);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly location = inject(Location);
  readonly state = inject(MerchantStateService);

  readonly canEdit = this.auth.hasPermission('merchants.edit');
  readonly canApprove = this.auth.hasPermission('merchants.approve');
  readonly canViewPayments = this.auth.hasPermission('payments.view');
  readonly canViewIntegration = this.auth.hasPermission('integration.view');
  readonly canViewProviders = this.auth.hasPermission('providers.view');
  readonly canViewAudit = this.auth.hasPermission('audit.view');

  readonly MerchantStatus = MerchantStatus;
  readonly MerchantKybState = MerchantKybState;
  readonly MerchantDocumentStatus = MerchantDocumentStatus;
  readonly DocumentVerificationVerdict = DocumentVerificationVerdict;
  readonly MerchantAdminAction = MerchantAdminAction;

  // Onboarding decision guards (mirror the Merchant backend state machine).
  readonly canStartReview = canStartReview;
  readonly canRequestInformation = canRequestInformation;
  readonly canApproveApplication = canApproveApplication;
  readonly canRejectApplication = canRejectApplication;
  readonly isReapproval = isReapproval;

  readonly merchantId = signal<string>('');
  readonly profile = signal<AdminMerchantProfileDto | null>(null);
  readonly loading = signal<boolean>(true);
  readonly error = signal<string | null>(null);

  readonly activeTab = signal<string>('overview');
  readonly tabLoading = signal<boolean>(false);

  // Tab Data Signals
  readonly review = signal<AdminMerchantReviewDetailDto | null>(null);
  readonly documents = signal<AdminMerchantDocumentDto[]>([]);
  /** True once documents have been fetched for the current merchant (KYB approval gate depends on them). */
  readonly documentsLoaded = signal<boolean>(false);
  readonly KYB_UNDER_REVIEW_APPROVAL_MESSAGE = KYB_UNDER_REVIEW_APPROVAL_MESSAGE;
  readonly opsUsers = signal<AdminMerchantOpsUserDto[]>([]);

  // Transactions tab (Payment: admin/transactions?merchantId=)
  readonly transactionStatuses = TRANSACTION_STATUSES;
  readonly txPageSize = 10;
  readonly txPage = signal<AdminTransactionPage | null>(null);
  readonly txLoaded = signal(false);
  readonly txLoading = signal(false);
  readonly txError = signal<string | null>(null);
  readonly txUnavailable = signal(false);
  readonly txStatus = signal('');
  readonly txPageNumber = signal(1);
  private txGen = 0;

  // Integration tab (Payment: admin/merchant-integrations?merchantId=)
  readonly providerIntegrations = signal<MerchantIntegrationDto[]>([]);
  readonly integrationsLoaded = signal(false);
  readonly integrationsLoading = signal(false);
  readonly integrationsError = signal<string | null>(null);
  readonly integrationsUnavailable = signal(false);

  // History tab (Admin's own audit trail: admin/audit?merchantId=)
  readonly auditHistory = signal<AdminAuditLogDto[]>([]);
  readonly historyLoaded = signal(false);
  readonly historyLoading = signal(false);
  readonly historyError = signal<string | null>(null);

  readonly financeLoaded = signal(false);
  readonly financeBalance = signal<MerchantLedgerBalanceDto | null>(null);
  readonly financeBalanceError = signal<string | null>(null);
  readonly financeSummary = signal<MerchantFinancialSummaryDto | null>(null);
  readonly financeSummaryError = signal<string | null>(null);
  readonly financeEntries = signal<LedgerEntrySummaryDto[]>([]);
  readonly financeEntriesError = signal<string | null>(null);
  readonly financeRefunds = signal<PaymentRefundDto[]>([]);
  readonly financeRefundsError = signal<string | null>(null);
  readonly financePayouts = signal<PaymentPayoutDto[]>([]);
  readonly financePayoutsError = signal<string | null>(null);
  readonly selectedPayout = signal<PaymentPayoutDto | null>(null);
  readonly selectedPayoutError = signal<string | null>(null);
  readonly payoutDetailBusy = signal(false);
  readonly financeVelocity = signal<VelocityCounterDto[]>([]);
  readonly financeVelocityError = signal<string | null>(null);
  readonly financeRules = signal<PaymentRiskRuleDto[]>([]);
  readonly financeRulesError = signal<string | null>(null);
  readonly financeStatements = signal<ReconciliationStatementDto[]>([]);
  readonly financeStatementsError = signal<string | null>(null);
  readonly selectedStatement = signal<ReconciliationStatementDto | null>(null);
  readonly statementExceptions = signal<ReconciliationItemDto[]>([]);
  readonly statementDetailError = signal<string | null>(null);
  readonly statementDetailBusy = signal(false);
  private financePending = 0;
  private financeGen = 0;

  // Action / Modal State
  readonly confirmAction = signal<{
    action: MerchantAdminAction | string;
    title: string;
    description: string;
    requiresReason: boolean;
  } | null>(null);
  readonly actionNote = signal<string>('');
  readonly actionBusy = signal<boolean>(false);

  readonly noteDraft = signal<string>('');
  readonly noteBusy = signal<boolean>(false);

  readonly verifyBusy = signal<string | null>(null);
  readonly openBusy = signal<string | null>(null);

  readonly docConfirmReject = signal<AdminMerchantDocumentDto | null>(null);
  readonly docRejectReason = signal<string>('');

  readonly tabs: TabDefinition[] = [
    { id: 'overview', label: 'Overview', icon: 'grid' },
    { id: 'users', label: 'Users', icon: 'users' },
    { id: 'transactions', label: 'Transactions', icon: 'credit-card' },
    { id: 'finance', label: 'Finance', icon: 'wallet' },
    { id: 'integration', label: 'Integration', icon: 'cpu' },
    { id: 'history', label: 'History', icon: 'clock' },
    { id: 'review', label: 'Review & KYB', icon: 'shield-check' },
    { id: 'actions', label: 'Actions', icon: 'zap' }
  ];

  ngOnInit(): void {
    this.route.paramMap.subscribe(params => {
      const id = params.get('id');
      if (id && id !== this.merchantId()) {
        this.merchantId.set(id);
        this.resetTabData();
        this.loadProfile(id);
      }
    });

    this.route.queryParamMap.subscribe(params => {
      const tab = params.get('tab');
      if (tab && this.tabs.some(t => t.id === tab) && tab !== this.activeTab()) {
        this.activeTab.set(tab);
        if (this.merchantId()) {
          this.loadTabData(tab, this.merchantId());
        }
      }
    });
  }

  loadProfile(id: string): void {
    this.loading.set(true);
    this.error.set(null);

    this.api.get<AdminMerchantProfileDto>(`${API}/${id}`).subscribe({
      next: r => {
        this.profile.set(r.data);
        this.loading.set(false);
        // Documents drive the KYB state, which gates approval from any tab.
        this.loadDocuments(id);
        // Load initial tab data
        this.loadTabData(this.activeTab(), id);
      },
      error: err => {
        this.error.set(ApiService.errorMessage(err));
        this.loading.set(false);
      }
    });
    // Risk flags: no owner module serves them yet; the Overview card shows a notice instead.
  }

  setTab(tab: string): void {
    if (this.activeTab() === tab) return;
    this.activeTab.set(tab);
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { tab },
      queryParamsHandling: 'merge',
      replaceUrl: true
    });
    const id = this.merchantId();
    if (id) {
      this.loadTabData(tab, id);
    }
  }

  loadTabData(tab: string, id: string): void {
    if (tab === 'review') {
      if (!this.review()) {
        this.tabLoading.set(true);
        this.api.get<AdminMerchantReviewDetailDto>(`${API}/${id}/review`).subscribe({
          next: r => {
            this.review.set(r.data);
            this.tabLoading.set(false);
          },
          error: () => this.tabLoading.set(false)
        });
      }
      if (!this.documentsLoaded()) {
        this.loadDocuments(id);
      }
    } else if (tab === 'users') {
      if (this.opsUsers().length === 0) {
        this.tabLoading.set(true);
        this.api.get<AdminMerchantOpsUserDto[]>(`${API}/${id}/users`).subscribe({
          next: r => {
            this.opsUsers.set(r.data ?? []);
            this.tabLoading.set(false);
          },
          error: () => {
            this.opsUsers.set([]);
            this.tabLoading.set(false);
          }
        });
      }
    } else if (tab === 'transactions') {
      if (!this.txLoaded() && this.canViewPayments) {
        this.loadTransactions(id);
      }
    } else if (tab === 'integration') {
      if (!this.integrationsLoaded() && this.canViewProviders) {
        this.loadIntegrations(id);
      }
    } else if (tab === 'history') {
      if (!this.historyLoaded() && this.canViewAudit) {
        this.loadHistory(id);
      }
    } else if (tab === 'finance') {
      if (!this.financeLoaded()) {
        this.loadFinance(id);
      }
    }
  }

  loadDocuments(id: string): void {
    this.api.get<AdminMerchantDocumentDto[]>(`${API}/${id}/documents`).subscribe({
      next: r => {
        this.documents.set(r.data ?? []);
        this.documentsLoaded.set(true);
      },
      error: () => {
        this.documents.set([]);
        this.documentsLoaded.set(false);
      }
    });
  }

  refresh(): void {
    const id = this.merchantId();
    if (!id) return;
    this.resetTabData();
    this.loadProfile(id);
  }

  /** Clears every lazily loaded tab so the next visit re-fetches (refresh or a different merchant). */
  private resetTabData(): void {
    this.review.set(null);
    this.documents.set([]);
    this.documentsLoaded.set(false);
    this.opsUsers.set([]);

    this.txGen++;
    this.txPage.set(null);
    this.txLoaded.set(false);
    this.txLoading.set(false);
    this.txError.set(null);
    this.txUnavailable.set(false);
    this.txStatus.set('');
    this.txPageNumber.set(1);

    this.providerIntegrations.set([]);
    this.integrationsLoaded.set(false);
    this.integrationsLoading.set(false);
    this.integrationsError.set(null);
    this.integrationsUnavailable.set(false);

    this.auditHistory.set([]);
    this.historyLoaded.set(false);
    this.historyLoading.set(false);
    this.historyError.set(null);

    this.resetFinance();
  }

  // ── Transactions tab ────────────────────────────────────────────────────────

  loadTransactions(id: string): void {
    const gen = ++this.txGen;
    this.txLoaded.set(true);
    this.txLoading.set(true);
    this.txError.set(null);
    this.txUnavailable.set(false);

    this.api.get<AdminTransactionPage>('admin/transactions', {
      merchantId: id,
      pageNumber: this.txPageNumber(),
      pageSize: this.txPageSize,
      status: this.txStatus() || undefined,
      sortBy: 'createdAtUtc',
      sortDirection: 'desc'
    }).subscribe({
      next: r => {
        if (gen !== this.txGen) return;
        this.txPage.set(r.data);
        this.txLoading.set(false);
      },
      error: err => {
        if (gen !== this.txGen) return;
        this.txPage.set(null);
        if (ApiService.isOwnerUnavailable(err)) {
          this.txUnavailable.set(true);
        } else {
          this.txError.set(ApiService.errorMessage(err));
        }
        this.txLoading.set(false);
      }
    });
  }

  setTxStatus(status: string): void {
    this.txStatus.set(status);
    this.txPageNumber.set(1);
    const id = this.merchantId();
    if (id) this.loadTransactions(id);
  }

  txGoToPage(page: number): void {
    const total = Math.max(1, this.txPage()?.totalPages ?? 1);
    const next = Math.min(Math.max(1, page), total);
    if (next === this.txPageNumber()) return;
    this.txPageNumber.set(next);
    const id = this.merchantId();
    if (id) this.loadTransactions(id);
  }

  /** Opens the platform Transactions page filtered to this merchant, optionally with one transaction's detail. */
  openTransaction(tx?: AdminTransactionDto): void {
    const merchantId = this.merchantId();
    if (!merchantId) return;
    const name = this.displayName(this.profile());
    if (name !== '—') this.merchantNames.remember(merchantId, name);
    void this.router.navigate(['/transactions'], {
      queryParams: tx ? { merchantId, transaction: tx.id } : { merchantId }
    });
  }

  /** admin/transactions amounts are major units (same formatting as the Transactions page). */
  fmtMoney(amount: number | null | undefined, currency: string | null | undefined): string {
    if (amount === null || amount === undefined || Number.isNaN(amount)) return '—';
    return `${currency ?? 'ETB'} ${amount.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;
  }

  // ── Integration tab ─────────────────────────────────────────────────────────

  loadIntegrations(id: string): void {
    this.integrationsLoaded.set(true);
    this.integrationsLoading.set(true);
    this.integrationsError.set(null);
    this.integrationsUnavailable.set(false);

    this.api.get<MerchantIntegrationDto[]>('admin/merchant-integrations', { merchantId: id }).subscribe({
      next: r => {
        if (id !== this.merchantId()) return;
        this.providerIntegrations.set(r.data ?? []);
        this.integrationsLoading.set(false);
      },
      error: err => {
        if (id !== this.merchantId()) return;
        this.providerIntegrations.set([]);
        if (ApiService.isOwnerUnavailable(err)) {
          this.integrationsUnavailable.set(true);
        } else {
          this.integrationsError.set(ApiService.errorMessage(err));
        }
        this.integrationsLoading.set(false);
      }
    });
  }

  paymentMethodList(methods: string | null | undefined): string[] {
    return (methods ?? '').split(',').map(m => m.trim()).filter(Boolean);
  }

  // ── History tab ─────────────────────────────────────────────────────────────

  loadHistory(id: string): void {
    this.historyLoaded.set(true);
    this.historyLoading.set(true);
    this.historyError.set(null);

    this.api.get<PagedResult<AdminAuditLogDto>>('admin/audit', { merchantId: id, page: 1, pageSize: 50 }).subscribe({
      next: r => {
        if (id !== this.merchantId()) return;
        this.auditHistory.set(r.data?.items ?? []);
        this.historyLoading.set(false);
      },
      error: err => {
        if (id !== this.merchantId()) return;
        this.auditHistory.set([]);
        this.historyError.set(ApiService.errorMessage(err));
        this.historyLoading.set(false);
      }
    });
  }

  auditActor(row: AdminAuditLogDto): string {
    return row.actorName || row.actorId || row.actorType || 'system';
  }

  goBack(): void {
    const qp = this.state.getQueryParams();
    void this.router.navigate(['/merchants'], { queryParams: qp });
  }

  displayName(p: { legalName?: string | null; name?: string | null } | null): string {
    return p?.legalName || p?.name || '—';
  }

  initial(p: { legalName?: string | null; name?: string | null } | null): string {
    const name = this.displayName(p);
    return name === '—' ? '?' : name.charAt(0).toUpperCase();
  }

  fmtDate(v: string | null | undefined): string {
    if (!v) return '—';
    try {
      return new Date(v).toLocaleDateString('en-GB', {
        day: '2-digit',
        month: 'short',
        year: 'numeric',
        hour: '2-digit',
        minute: '2-digit'
      });
    } catch {
      return v;
    }
  }

  fmtDateOnly(v: string | null | undefined): string {
    if (!v) return '—';
    try {
      return new Date(v).toLocaleDateString('en-GB', {
        day: '2-digit',
        month: 'short',
        year: 'numeric'
      });
    } catch {
      return v;
    }
  }

  fmtEtb(minor: number | null | undefined, currency = 'ETB'): string {
    if (minor === null || minor === undefined || Number.isNaN(minor)) return '—';
    const major = minor / 100;
    return `${major.toLocaleString('en-ET', { minimumFractionDigits: 2, maximumFractionDigits: 2 })} ${currency}`;
  }

  getKybStatus(): string {
    const status = this.profile()?.status;
    if (this.documentsLoaded() && this.documents().length > 0) return deriveKybState(this.documents(), status);
    const checklistStatus = this.review()?.checklist?.verificationStatus;
    if (checklistStatus) return checklistStatus;
    if (status === MerchantStatus.Approved || status === MerchantStatus.Active) return MerchantKybState.Verified;
    if (status === MerchantStatus.UnderReview || status === MerchantStatus.Submitted) return MerchantKybState.UnderReview;
    if (status === MerchantStatus.Remediation) return MerchantKybState.RemediationRequired;
    return MerchantKybState.NotSubmitted;
  }

  fmtFileSize(bytes: number): string {
    if (!bytes || bytes <= 0) return '0 B';
    const units = ['B', 'KB', 'MB', 'GB'];
    const i = Math.floor(Math.log(bytes) / Math.log(1024));
    return `${(bytes / Math.pow(1024, i)).toFixed(1)} ${units[i]}`;
  }

  copyToClipboard(text: string | null | undefined, label: string): void {
    if (!text) return;
    if (navigator?.clipboard?.writeText) {
      void navigator.clipboard.writeText(text);
      this.toast.success(`${label} copied to clipboard.`);
    } else {
      // Fallback
      const ta = document.createElement('textarea');
      ta.value = text;
      document.body.appendChild(ta);
      ta.select();
      document.execCommand('copy');
      document.body.removeChild(ta);
      this.toast.success(`${label} copied to clipboard.`);
    }
  }

  openDocument(doc: AdminMerchantDocumentDto): void {
    const id = this.merchantId();
    if (!id || this.openBusy()) return;
    this.openBusy.set(doc.id);
    this.documentViewer.open(id, doc, () => this.openBusy.set(null));
  }

  verifyDocument(doc: AdminMerchantDocumentDto, verdict: DocumentVerificationVerdict): void {
    const id = this.merchantId();
    if (!id || this.verifyBusy()) return;

    if (verdict === DocumentVerificationVerdict.Rejected) {
      this.docConfirmReject.set(doc);
      this.docRejectReason.set('');
      return;
    }

    this.verifyBusy.set(doc.id);
    this.api.put(`${API}/${id}/documents/${doc.id}/verification`, {
      verdict: DocumentVerificationVerdict.Verified,
      reason: null
    }).subscribe({
      next: () => {
        this.verifyBusy.set(null);
        this.toast.success(`Document verified.`);
        // Reload documents and review
        this.api.get<AdminMerchantDocumentDto[]>(`${API}/${id}/documents`).subscribe(res => {
          this.documents.set(res.data ?? []);
        });
        this.api.get<AdminMerchantReviewDetailDto>(`${API}/${id}/review`).subscribe(res => {
          this.review.set(res.data);
        });
      },
      error: err => {
        this.verifyBusy.set(null);
        this.toast.error(ApiService.errorMessage(err));
      }
    });
  }

  confirmDocumentRejection(): void {
    const doc = this.docConfirmReject();
    const id = this.merchantId();
    const reason = this.docRejectReason().trim();
    if (!doc || !id || this.verifyBusy()) return;
    if (reason.length < 3) {
      this.toast.error('A rejection reason of at least 3 characters is required.');
      return;
    }

    this.verifyBusy.set(doc.id);
    this.api.put(`${API}/${id}/documents/${doc.id}/verification`, {
      verdict: DocumentVerificationVerdict.Rejected,
      reason
    }).subscribe({
      next: () => {
        this.verifyBusy.set(null);
        this.docConfirmReject.set(null);
        this.toast.success(`Document marked as rejected.`);
        // Reload documents and review
        this.api.get<AdminMerchantDocumentDto[]>(`${API}/${id}/documents`).subscribe(res => {
          this.documents.set(res.data ?? []);
        });
        this.api.get<AdminMerchantReviewDetailDto>(`${API}/${id}/review`).subscribe(res => {
          this.review.set(res.data);
        });
      },
      error: err => {
        this.verifyBusy.set(null);
        this.toast.error(ApiService.errorMessage(err));
      }
    });
  }

  cancelDocumentRejection(): void {
    this.docConfirmReject.set(null);
    this.docRejectReason.set('');
  }

  addNote(): void {
    const id = this.merchantId();
    const notes = this.noteDraft().trim();
    if (!id || notes.length < 3 || this.noteBusy()) return;
    this.noteBusy.set(true);

    this.api.post(`${API}/${id}/review-notes`, { notes }).subscribe({
      next: () => {
        this.noteBusy.set(false);
        this.noteDraft.set('');
        this.toast.success('Review note added successfully.');
        this.api.get<AdminMerchantReviewDetailDto>(`${API}/${id}/review`).subscribe(res => {
          this.review.set(res.data);
        });
      },
      error: err => {
        this.noteBusy.set(false);
        this.toast.error(ApiService.errorMessage(err));
      }
    });
  }

  requestAction(action: MerchantAdminAction | string): void {
    if (action === MerchantAdminAction.Approve && this.isApprovalBlockedByKyb()) {
      this.toast.error(this.approvalBlockedReason());
      return;
    }

    let title = '';
    let description = '';
    let requiresReason = false;
    const reapproval = isReapproval(this.profile()?.status);

    if (action === MerchantAdminAction.StartReview) {
      title = reapproval ? 'Re-open Review' : 'Start Review';
      description = reapproval
        ? 'This will re-open the previously rejected application and move it back to Under Review.'
        : 'This will transition the merchant application to Under Review status and allow compliance review.';
      requiresReason = false;
    } else if (action === MerchantAdminAction.RequestInformation) {
      title = 'Request Information (Remediation)';
      description = 'Notify the merchant that additional clarification or documents are required.';
      requiresReason = true;
    } else if (action === MerchantAdminAction.Approve) {
      title = reapproval ? 'Re-approve Application' : 'Approve Application';
      description = reapproval
        ? 'Re-approve this previously rejected merchant and activate them to process payments.'
        : 'Approve this merchant application and activate them to process payments.';
      requiresReason = false;
    } else if (action === MerchantAdminAction.Reject) {
      title = 'Reject Application';
      description = 'Reject this merchant application. The merchant will not be permitted to process payments.';
      requiresReason = true;
    } else if (action === MerchantAdminAction.Suspend) {
      title = 'Suspend Merchant';
      description = 'Suspend this merchant account. They will not be able to process payments until reinstated.';
      requiresReason = true;
    } else if (action === MerchantAdminAction.Reinstate) {
      title = 'Reinstate Merchant';
      description = 'Reinstate this merchant to Active status and restore payment operations.';
      requiresReason = true;
    } else if (action === MerchantAdminAction.Restrict) {
      title = 'Restrict Merchant';
      description = 'Restrict operational capabilities for this merchant. They can later be reinstated to Active.';
      requiresReason = true;
    } else if (action === MerchantAdminAction.Close) {
      title = 'Close Merchant';
      description = 'Permanently close this merchant account. This cannot be undone from the admin console.';
      requiresReason = true;
    }

    this.confirmAction.set({ action, title, description, requiresReason });
    this.actionNote.set('');
  }

  /**
   * Approval is blocked while KYB is under review (documents still pending verification),
   * and until documents have loaded so the KYB state is known.
   */
  isApprovalBlockedByKyb(): boolean {
    if (!this.documentsLoaded()) return true;
    return deriveKybState(this.documents(), this.profile()?.status) === MerchantKybState.UnderReview;
  }

  approvalBlockedReason(): string {
    return this.documentsLoaded() ? KYB_UNDER_REVIEW_APPROVAL_MESSAGE : 'Checking KYB status…';
  }

  /** All application decisions and lifecycle changes live in the Actions tab. */
  openActionsTab(): void {
    this.setTab('actions');
  }

  canSuspend(status: MerchantStatus): boolean {
    return status !== MerchantStatus.Draft
      && status !== MerchantStatus.Suspended
      && status !== MerchantStatus.Closed;
  }

  canRestrict(status: MerchantStatus): boolean {
    return status === MerchantStatus.Active || status === MerchantStatus.Approved;
  }

  canReinstate(status: MerchantStatus): boolean {
    return status === MerchantStatus.Suspended || status === MerchantStatus.Restricted;
  }

  canClose(status: MerchantStatus): boolean {
    return status !== MerchantStatus.Closed;
  }

  cancelAction(): void {
    this.confirmAction.set(null);
    this.actionNote.set('');
  }

  executeAction(): void {
    const ctx = this.confirmAction();
    const id = this.merchantId();
    if (!ctx || !id || this.actionBusy()) return;

    if (ctx.action === MerchantAdminAction.Approve && this.isApprovalBlockedByKyb()) {
      this.toast.error(this.approvalBlockedReason());
      return;
    }

    if (ctx.requiresReason && this.actionNote().trim().length < 3) {
      this.toast.error('A reason of at least 3 characters is required.');
      return;
    }

    this.actionBusy.set(true);
    const note = this.actionNote().trim();
    const body = ctx.requiresReason || ctx.action === MerchantAdminAction.Approve
      ? { reason: note || defaultApprovalReason(this.profile()?.status) }
      : {};

    this.api.post(`${API}/${id}/${ctx.action}`, body).subscribe({
      next: () => {
        this.actionBusy.set(false);
        this.confirmAction.set(null);
        this.toast.success(`Merchant ${ctx.action.replace('-', ' ')} action executed successfully.`);
        this.refresh();
      },
      error: err => {
        this.actionBusy.set(false);
        this.toast.error(ApiService.errorMessage(err));
      }
    });
  }

  valueOf(e: Event): string {
    return (e.target as HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement).value;
  }

  resetFinance(): void {
    this.financeGen++;
    this.financePending = 0;
    this.tabLoading.set(false);
    this.financeLoaded.set(false);
    this.financeBalance.set(null);
    this.financeBalanceError.set(null);
    this.financeSummary.set(null);
    this.financeSummaryError.set(null);
    this.financeEntries.set([]);
    this.financeEntriesError.set(null);
    this.financeRefunds.set([]);
    this.financeRefundsError.set(null);
    this.financePayouts.set([]);
    this.financePayoutsError.set(null);
    this.selectedPayout.set(null);
    this.selectedPayoutError.set(null);
    this.payoutDetailBusy.set(false);
    this.financeVelocity.set([]);
    this.financeVelocityError.set(null);
    this.financeRules.set([]);
    this.financeRulesError.set(null);
    this.financeStatements.set([]);
    this.financeStatementsError.set(null);
    this.selectedStatement.set(null);
    this.statementExceptions.set([]);
    this.statementDetailError.set(null);
    this.statementDetailBusy.set(false);
  }

  loadFinance(id: string): void {
    const gen = this.financeGen;
    this.financeLoaded.set(true);
    this.financePending = 0;

    this.financeBalanceError.set(null);
    this.financeSummaryError.set(null);
    this.financeEntriesError.set(null);
    this.financeRefundsError.set(null);
    this.financePayoutsError.set(null);
    this.financeVelocityError.set(null);
    this.financeRulesError.set(null);
    this.financeStatementsError.set(null);

    this.beginFinanceCall();
    this.api.get<MerchantLedgerBalanceDto>(`payments/ledger/merchants/${id}/balance`, { currency: 'ETB' }).subscribe({
      next: r => {
        if (!this.isFinanceGen(gen)) return;
        this.financeBalance.set(r.data);
        this.endFinanceCall(gen);
      },
      error: err => {
        if (!this.isFinanceGen(gen)) return;
        this.financeBalance.set(null);
        this.financeBalanceError.set(ApiService.errorMessage(err));
        this.endFinanceCall(gen);
      }
    });

    this.beginFinanceCall();
    this.api.get<MerchantFinancialSummaryDto>(`payments/reports/merchants/${id}/summary`).subscribe({
      next: r => {
        if (!this.isFinanceGen(gen)) return;
        this.financeSummary.set(r.data);
        this.endFinanceCall(gen);
      },
      error: err => {
        if (!this.isFinanceGen(gen)) return;
        this.financeSummary.set(null);
        this.financeSummaryError.set(ApiService.errorMessage(err));
        this.endFinanceCall(gen);
      }
    });

    this.beginFinanceCall();
    this.api.get<LedgerEntrySummaryDto[]>(`payments/ledger/merchants/${id}/entries`).subscribe({
      next: r => {
        if (!this.isFinanceGen(gen)) return;
        this.financeEntries.set(r.data ?? []);
        this.endFinanceCall(gen);
      },
      error: err => {
        if (!this.isFinanceGen(gen)) return;
        this.financeEntries.set([]);
        this.financeEntriesError.set(ApiService.errorMessage(err));
        this.endFinanceCall(gen);
      }
    });

    this.beginFinanceCall();
    this.api.get<PaymentRefundDto[]>(`payments/refunds/merchants/${id}`).subscribe({
      next: r => {
        if (!this.isFinanceGen(gen)) return;
        this.financeRefunds.set(r.data ?? []);
        this.endFinanceCall(gen);
      },
      error: err => {
        if (!this.isFinanceGen(gen)) return;
        this.financeRefunds.set([]);
        this.financeRefundsError.set(ApiService.errorMessage(err));
        this.endFinanceCall(gen);
      }
    });

    this.beginFinanceCall();
    this.api.get<PaymentPayoutDto[]>(`payments/payouts/merchants/${id}`).subscribe({
      next: r => {
        if (!this.isFinanceGen(gen)) return;
        this.financePayouts.set(r.data ?? []);
        this.endFinanceCall(gen);
      },
      error: err => {
        if (!this.isFinanceGen(gen)) return;
        this.financePayouts.set([]);
        this.financePayoutsError.set(ApiService.errorMessage(err));
        this.endFinanceCall(gen);
      }
    });

    this.beginFinanceCall();
    this.api.get<VelocityCounterDto[]>(`payments/risk/merchants/${id}/velocity`).subscribe({
      next: r => {
        if (!this.isFinanceGen(gen)) return;
        this.financeVelocity.set(r.data ?? []);
        this.endFinanceCall(gen);
      },
      error: err => {
        if (!this.isFinanceGen(gen)) return;
        this.financeVelocity.set([]);
        this.financeVelocityError.set(ApiService.errorMessage(err));
        this.endFinanceCall(gen);
      }
    });

    this.beginFinanceCall();
    // Payment's staff endpoint (payments.view), not the anonymous payments/risk/rules.
    this.api.get<PaymentRiskRuleDto[]>(`admin/risk/rules`).subscribe({
      next: r => {
        if (!this.isFinanceGen(gen)) return;
        this.financeRules.set((r.data ?? []).filter(rule => !rule.merchantId || rule.merchantId === id));
        this.endFinanceCall(gen);
      },
      error: err => {
        if (!this.isFinanceGen(gen)) return;
        this.financeRules.set([]);
        this.financeRulesError.set(ApiService.errorMessage(err));
        this.endFinanceCall(gen);
      }
    });

    this.beginFinanceCall();
    this.api.get<ReconciliationStatementDto[]>(`payments/reconciliation/statements`).subscribe({
      next: r => {
        if (!this.isFinanceGen(gen)) return;
        this.financeStatements.set((r.data ?? []).filter(row => row.merchantId === id));
        this.endFinanceCall(gen);
      },
      error: err => {
        if (!this.isFinanceGen(gen)) return;
        this.financeStatements.set([]);
        this.financeStatementsError.set(ApiService.errorMessage(err));
        this.endFinanceCall(gen);
      }
    });
  }

  openPayout(payoutId: string): void {
    this.payoutDetailBusy.set(true);
    this.selectedPayoutError.set(null);
    this.api.get<PaymentPayoutDto>(`payments/payouts/${payoutId}`).subscribe({
      next: r => {
        this.selectedPayout.set(r.data);
        this.payoutDetailBusy.set(false);
      },
      error: err => {
        this.selectedPayout.set(null);
        this.selectedPayoutError.set(ApiService.errorMessage(err));
        this.payoutDetailBusy.set(false);
      }
    });
  }

  closePayout(): void {
    this.selectedPayout.set(null);
    this.selectedPayoutError.set(null);
    this.payoutDetailBusy.set(false);
  }

  openStatement(statementId: string): void {
    this.statementDetailBusy.set(true);
    this.statementDetailError.set(null);
    this.statementExceptions.set([]);

    this.api.get<ReconciliationStatementDto>(`payments/reconciliation/statements/${statementId}`).subscribe({
      next: r => this.selectedStatement.set(r.data),
      error: err => {
        this.selectedStatement.set(null);
        this.statementDetailError.set(ApiService.errorMessage(err));
        this.statementDetailBusy.set(false);
      }
    });

    this.api.get<ReconciliationItemDto[]>(`payments/reconciliation/statements/${statementId}/exceptions`).subscribe({
      next: r => {
        this.statementExceptions.set(r.data ?? []);
        this.statementDetailBusy.set(false);
      },
      error: err => {
        this.statementExceptions.set([]);
        if (!this.statementDetailError()) {
          this.statementDetailError.set(ApiService.errorMessage(err));
        }
        this.statementDetailBusy.set(false);
      }
    });
  }

  closeStatement(): void {
    this.selectedStatement.set(null);
    this.statementExceptions.set([]);
    this.statementDetailError.set(null);
    this.statementDetailBusy.set(false);
  }

  private isFinanceGen(gen: number): boolean {
    return this.financeGen === gen;
  }

  private beginFinanceCall(): void {
    this.financePending++;
    this.tabLoading.set(true);
  }

  private endFinanceCall(gen: number): void {
    if (!this.isFinanceGen(gen)) return;
    this.financePending = Math.max(0, this.financePending - 1);
    if (this.financePending === 0) {
      this.tabLoading.set(false);
    }
  }
}
