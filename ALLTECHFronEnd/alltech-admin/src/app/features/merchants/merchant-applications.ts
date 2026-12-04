import { Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TitleCasePipe } from '@angular/common';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import {
  AdminMerchantListItemDto,
  AdminMerchantProfileDto,
  AdminMerchantReviewDetailDto,
  AdminMerchantDocumentDto,
  AdminMerchantOpsUserDto,
  AdminMerchantRiskFlagDto,
  MerchantStatus,
  MerchantKybState,
  DocumentVerificationVerdict
} from '../../shared/models/admin';
import { PagedResult } from '../../shared/models/identity';
import { OwnerUnavailable } from '../../shared/components/owner-unavailable/owner-unavailable';
import { deriveKybState } from './merchant-kyb';
import { hasOnboardingDecision } from './merchant-transitions';
import { MerchantDocumentViewer } from './merchant-document-viewer.service';

const API = 'admin/merchants';

@Component({
  selector: 'app-merchant-applications',
  standalone: true,
  imports: [RouterLink, TitleCasePipe, OwnerUnavailable],
  templateUrl: './merchant-applications.html',
  styleUrl: './merchant-applications.scss'
})
export class MerchantApplications implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);
  private readonly documentViewer = inject(MerchantDocumentViewer);

  readonly canEdit = this.auth.hasPermission('merchants.edit');
  readonly canApprove = this.auth.hasPermission('merchants.approve');

  readonly MerchantStatus = MerchantStatus;
  readonly DocumentVerificationVerdict = DocumentVerificationVerdict;

  readonly page = signal(1);
  readonly pageSize = 20;
  readonly items = signal<PagedResult<AdminMerchantListItemDto> | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly fromSeed = signal(false);

  private readonly reviewStates: string[] = [
    MerchantStatus.UnderReview,
    MerchantStatus.Submitted,
    MerchantKybState.RemediationRequired
  ];

  readonly selected = signal<AdminMerchantListItemDto | null>(null);
  readonly profile = signal<AdminMerchantProfileDto | null>(null);
  readonly review = signal<AdminMerchantReviewDetailDto | null>(null);
  readonly documents = signal<AdminMerchantDocumentDto[]>([]);
  readonly detailOpen = signal(false);
  readonly detailLoading = signal(false);
  readonly activeTab = signal('overview');

  readonly noteDraft = signal('');
  readonly noteBusy = signal(false);
  readonly verifyBusy = signal<string | null>(null);
  readonly openBusy = signal<string | null>(null);
  readonly riskFlags = signal<AdminMerchantRiskFlagDto[]>([]);
  readonly opsUsers = signal<AdminMerchantOpsUserDto[]>([]);
  readonly drawerTabs = ['overview', 'users', 'transactions', 'review', 'documents', 'decision'];
  /** Decisions are made in the merchant detail Actions tab; this gates the link to it. */
  readonly hasOnboardingDecision = hasOnboardingDecision;

  /** Re-derive KYB state from freshly loaded documents so the approval gate reflects verifications made in the drawer. */
  private syncKybState(merchantId: string, docs: AdminMerchantDocumentDto[]): void {
    const current = this.selected();
    if (!current || current.id !== merchantId) return;
    const kybState = deriveKybState(docs, current.status);
    if (kybState === current.kybState) return;
    const updated = { ...current, kybState };
    this.selected.set(updated);
    const page = this.items();
    if (page) {
      this.items.set({ ...page, items: page.items.map(i => (i.id === merchantId ? updated : i)) });
    }
  }

  ngOnInit(): void { this.load(); }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.get<PagedResult<AdminMerchantListItemDto>>(API, {
      page: 1,
      pageSize: 100
    }).subscribe({
      next: r => {
        const raw = r.data?.items ?? [];
        const filtered = raw.filter(m =>
          this.reviewStates.includes(m.kybState) || this.reviewStates.includes(m.status));
        const total = filtered.length;
        const totalPages = Math.max(1, Math.ceil(total / this.pageSize) || 1);
        const page = Math.min(this.page(), totalPages);
        const start = (page - 1) * this.pageSize;
        this.items.set({
          page,
          pageSize: this.pageSize,
          totalCount: total,
          totalPages,
          items: filtered.slice(start, start + this.pageSize)
        });
        this.fromSeed.set((r.data as { source?: string } | null)?.source === 'seed');
        this.loading.set(false);
      },
      error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); this.fromSeed.set(false); }
    });
  }

  goTo(p: number): void { this.page.set(Math.max(1, Math.min(p, this.items()?.totalPages ?? 1))); this.load(); }

  displayName(m: { legalName?: string | null; name?: string | null } | null): string {
    return m?.legalName || m?.name || '—';
  }

  initial(m: { legalName?: string | null; name?: string | null } | null): string {
    const name = this.displayName(m);
    return name === '—' ? '?' : name.charAt(0).toUpperCase();
  }

  openDetail(m: AdminMerchantListItemDto): void {
    this.selected.set(m);
    this.detailOpen.set(true);
    this.detailLoading.set(true);
    this.activeTab.set('overview');
    this.profile.set(null);
    this.review.set(null);
    this.documents.set([]);
    this.opsUsers.set([]);
    this.riskFlags.set([]);
    this.api.get<AdminMerchantProfileDto>(`${API}/${m.id}`).subscribe({
      next: r => { this.profile.set(r.data); this.detailLoading.set(false); },
      error: () => this.detailLoading.set(false)
    });
    this.api.get<AdminMerchantRiskFlagDto[]>(`${API}/${m.id}/risk-flags`).subscribe({
      next: r => this.riskFlags.set(r.data ?? []),
      error: () => this.riskFlags.set([])
    });
  }

  closeDetail(): void {
    this.detailOpen.set(false);
    this.selected.set(null);
    this.profile.set(null);
    this.review.set(null);
  }

  setTab(tab: string): void {
    this.activeTab.set(tab);
    const m = this.selected();
    if (!m) return;
    if (tab === 'review' && !this.review()) {
      this.detailLoading.set(true);
      this.api.get<AdminMerchantReviewDetailDto>(`${API}/${m.id}/review`).subscribe({
        next: r => { this.review.set(r.data); this.detailLoading.set(false); },
        error: () => this.detailLoading.set(false)
      });
    }
    if (tab === 'documents') {
      this.detailLoading.set(true);
      this.api.get<AdminMerchantDocumentDto[]>(`${API}/${m.id}/documents`).subscribe({
        next: r => {
          this.documents.set(r.data ?? []);
          this.syncKybState(m.id, r.data ?? []);
          this.detailLoading.set(false);
        },
        error: () => this.detailLoading.set(false)
      });
    }
    if (tab === 'users') {
      this.detailLoading.set(true);
      // Merchant users are owned by Merchant.Api (admin/merchants/{id}/users), as in merchant-detail.
      this.api.get<AdminMerchantOpsUserDto[]>(`${API}/${m.id}/users`).subscribe({
        next: r => { this.opsUsers.set(r.data ?? []); this.detailLoading.set(false); },
        error: () => { this.opsUsers.set([]); this.detailLoading.set(false); }
      });
    }
  }

  addNote(): void {
    const m = this.selected();
    const notes = this.noteDraft().trim();
    if (!m || notes.length < 3 || this.noteBusy()) return;
    this.noteBusy.set(true);
    this.api.post(`${API}/${m.id}/review-notes`, { notes }).subscribe({
      next: () => {
        this.noteBusy.set(false);
        this.noteDraft.set('');
        this.toast.success('Review note added.');
        this.review.set(null);
        this.setTab('review');
      },
      error: e => { this.noteBusy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  openDocument(doc: AdminMerchantDocumentDto): void {
    const m = this.selected();
    if (!m || this.openBusy()) return;
    this.openBusy.set(doc.id);
    this.documentViewer.open(m.id, doc, () => this.openBusy.set(null));
  }

  verifyDocument(doc: AdminMerchantDocumentDto, verdict: DocumentVerificationVerdict): void {
    const m = this.selected();
    if (!m || this.verifyBusy()) return;
    this.verifyBusy.set(doc.id);
    this.api.put(`${API}/${m.id}/documents/${doc.id}/verification`, {
      verdict,
      reason: verdict === DocumentVerificationVerdict.Rejected ? 'Rejected by compliance review' : null
    }).subscribe({
      next: () => {
        this.verifyBusy.set(null);
        this.toast.success(`Document ${verdict}.`);
        this.setTab('documents');
      },
      error: e => { this.verifyBusy.set(null); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  fmtDate(v: string | null | undefined): string {
    if (!v) return '—';
    return new Date(v).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' });
  }

  valueOf(e: Event): string { return (e.target as HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement).value; }
}
