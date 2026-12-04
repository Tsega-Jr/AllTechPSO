import { Component, OnInit, OnDestroy, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';

import { PagedResult } from '../../../shared/models/api-response';
import { ApiService } from '../../../core/services/api.service';
import { AuthService } from '../../../core/services/auth.service';
import { SettlementStateService } from '../../../core/services/settlement-state.service';
import {
  LegalEntityType,
  MerchantDto,
  UpdateMerchantApplicationRequest,
  UpdateMerchantContactRequest,
  MerchantKybChecklistDto,
  MerchantDocumentDto,
  MerchantDocumentRequirementItemDto,
  MerchantDocumentTypeInfoDto,
  MerchantAuditLogDto,
  ProviderIntegrationDto,
  SettlementAccountDto,
  UpsertSettlementAccountRequest
} from '../../../shared/models/merchant';
import { REGISTERED_MERCHANT_STORAGE_KEY } from '../../auth/signup/signup';

interface DocumentTypeOption {
  value: string;
  label: string;
  desc: string;
  allowedExtensions?: string[];
  allowedMimeTypes?: string[];
  maxFileSizeBytes?: number;
}

export type AccountSubtab = 'business' | 'kyc' | 'status' | 'settlement' | 'history';

export interface AccountValidationError {
  title: string;
  description: string;
  tab: AccountSubtab;
  docType?: string;
  actionText?: string;
}

@Component({
  selector: 'app-account',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './account.html',
  styleUrl: './account.scss'
})
export class Account implements OnInit, OnDestroy {
  private readonly api = inject(ApiService);
  protected readonly auth = inject(AuthService);
  private readonly route = inject(ActivatedRoute);
  private readonly sanitizer = inject(DomSanitizer);
  private readonly settlementState = inject(SettlementStateService);

  // Dynamic settlement provider integrations
  protected settlementProviders: ProviderIntegrationDto[] = [];
  protected loadingSettlementProviders = false;
  get activeSettlementProviders(): ProviderIntegrationDto[] {
    return this.settlementProviders.filter(p => p.status === 'Active' || p.status === 0 || String(p.status).toLowerCase() === 'active');
  }

  // Settlement Account Native Tab State
  protected settlementAccount: SettlementAccountDto | null = null;
  protected loadingSettlement = false;
  protected savingSettlement = false;
  protected isSettlementEditing = false;
  protected showSettlementAccountNumber = false;
  protected settlementErrorMessage: string | null = null;
  protected settlementSuccessMessage: string | null = null;

  // Settlement Form Model
  protected selectedSettlementProviderCode = '';
  protected settlementAccountNumber = '';
  protected settlementAccountHolderName = '';

  // Settlement Touched State
  protected settlementBankTouched = false;
  protected settlementAccountNumberTouched = false;
  protected settlementAccountHolderTouched = false;

  // Active Subtab: 'business' | 'kyc' | 'status'
  protected activeTab: AccountSubtab = 'business';

  // Document Viewer / Preview State
  protected showPreviewModal = false;
  protected previewLoading = false;
  protected previewDoc: MerchantDocumentDto | null = null;
  protected previewUrl: string | null = null;
  protected previewSafeUrl: SafeResourceUrl | null = null;
  protected previewError: string | null = null;
  protected previewIsImage = false;
  protected previewIsPdf = false;

  // Global Component State
  protected loading = true;
  protected savingBusinessInfo = false;
  protected submittingApplication = false;
  protected errorMessage: string | null = null;
  protected successMessage: string | null = null;

  // Merchant Account Profile State
  protected merchant: MerchantDto | null = null;
  protected merchantId = '';
  protected status = 'Draft';
  protected organizationName: string | null = null;
  protected createdAtUtc: string | null = null;

  // Business Information Fields (FR-001)
  protected legalEntityType: LegalEntityType = LegalEntityType.PrivateLimitedCompany;
  protected legalName = '';
  protected tradeName = '';
  protected registrationNumber = '';
  protected tin = '';
  protected businessSector = 'Retail & Consumer Goods';
  protected physicalAddress = '';
  protected supportPhone = '';
  protected supportEmail = '';
  protected website = '';

  // KYC Verification Checklist State (FR-002)
  protected checklist: MerchantKybChecklistDto | null = null;
  protected checklistRefreshError: string | null = null;
  private checklistRefreshTimer: ReturnType<typeof setInterval> | null = null;
  private checklistRefreshInProgress = false;
  private readonly onAccountFocus = () => this.refreshChecklist();
  private readonly onAccountVisibilityChange = () => {
    if (document.visibilityState === 'visible') this.refreshChecklist();
  };

  // Upload Modal State
  protected showUploadModal = false;
  protected uploading = false;
  protected selectedDocType = 'TinCertificate';
  protected selectedFile: File | null = null;
  protected uploadRemark = '';
  protected uploadExpiresAt = '';
  protected uploadError: string | null = null;

  readonly legalEntityTypes: { value: LegalEntityType; label: string; desc: string }[] = [
    { value: LegalEntityType.PrivateLimitedCompany, label: 'Private Limited Company (PLC)', desc: 'Shareholders limited by shares; most common corporate entity.' },
    { value: LegalEntityType.ShareCompany, label: 'Share Company (S.C.)', desc: 'Joint stock company with transferable shares and public capital.' },
    { value: LegalEntityType.SoleProprietorship, label: 'Sole Proprietorship', desc: 'Individually owned business enterprise.' },
    { value: LegalEntityType.Partnership, label: 'Commercial Partnership', desc: 'General or limited liability commercial partnership.' },
    { value: LegalEntityType.PublicEnterprise, label: 'Public Enterprise', desc: 'State-owned or government parastatal corporation.' },
    { value: LegalEntityType.NonGovernmentalOrganization, label: 'NGO / Non-Profit', desc: 'Civil society or non-governmental organization.' },
    { value: LegalEntityType.Other, label: 'Other Legal Entity', desc: 'Other recognized Ethiopian legal structure.' }
  ];

  readonly businessSectors: string[] = [
    'Retail & Consumer Goods',
    'Hospitality, Travel & Hotels',
    'Food & Beverage / Restaurant',
    'E-Commerce & Digital Services',
    'Technology & Software',
    'Healthcare & Pharmaceuticals',
    'Transportation & Logistics',
    'Education & Training',
    'Financial Services & Fintech',
    'Manufacturing & Agriculture',
    'Professional Services',
    'Other Commercial Activities'
  ];

  protected documentTypes: DocumentTypeOption[] = [
    {
      value: 'trade_license',
      label: 'Trade License / Business License',
      desc: 'Valid, renewed commercial trading license for active year.',
      allowedExtensions: ['pdf'],
      allowedMimeTypes: ['application/pdf'],
      maxFileSizeBytes: 10 * 1024 * 1024
    },
    {
      value: 'tin_certificate',
      label: 'TIN Registration Certificate / TIN Number',
      desc: 'Ministry of Revenues taxpayer identification certificate.',
      allowedExtensions: ['pdf'],
      allowedMimeTypes: ['application/pdf'],
      maxFileSizeBytes: 10 * 1024 * 1024
    },
    {
      value: 'id_document',
      label: 'National ID / Identity Document',
      desc: 'Official national identification card or passport for key principal/director.',
      allowedExtensions: ['pdf', 'jpg', 'png'],
      allowedMimeTypes: ['application/pdf', 'image/jpeg', 'image/png'],
      maxFileSizeBytes: 10 * 1024 * 1024
    },
    {
      value: 'memorandum',
      label: 'Memorandum of Association',
      desc: 'Registered memorandum of association for legal entity structure.',
      allowedExtensions: ['pdf'],
      allowedMimeTypes: ['application/pdf'],
      maxFileSizeBytes: 10 * 1024 * 1024
    },
    {
      value: 'articles',
      label: 'Articles of Association',
      desc: 'Articles of association governing organizational operations.',
      allowedExtensions: ['pdf'],
      allowedMimeTypes: ['application/pdf'],
      maxFileSizeBytes: 10 * 1024 * 1024
    },
    {
      value: 'board_resolution',
      label: 'Board Resolution',
      desc: 'Official board resolution authorizing the establishment of the merchant payment account.',
      allowedExtensions: ['pdf'],
      allowedMimeTypes: ['application/pdf'],
      maxFileSizeBytes: 10 * 1024 * 1024
    }
  ];

  // Contact info editing state
  protected savingContactInfo = false;
  protected contactInfoSuccess: string | null = null;

  // Change history state
  protected auditLogs: MerchantAuditLogDto[] = [];
  protected loadingAuditLogs = false;
  protected auditLogsError: string | null = null;
  protected readonly auditLogPageSize = 10;
  protected auditLogPage = 1;
  protected auditLogTotalCount = 0;
  protected auditLogTotalPages = 0;

  get auditLogRangeStart(): number {
    return this.auditLogTotalCount === 0 ? 0 : (this.auditLogPage - 1) * this.auditLogPageSize + 1;
  }

  get auditLogRangeEnd(): number {
    return Math.min(this.auditLogPage * this.auditLogPageSize, this.auditLogTotalCount);
  }

  get auditLogPageNumbers(): number[] {
    const visiblePageCount = 5;
    const firstPage = Math.max(
      1,
      Math.min(this.auditLogPage - Math.floor(visiblePageCount / 2), this.auditLogTotalPages - visiblePageCount + 1)
    );
    const lastPage = Math.min(this.auditLogTotalPages, firstPage + visiblePageCount - 1);
    return Array.from({ length: Math.max(0, lastPage - firstPage + 1) }, (_, index) => firstPage + index);
  }

  // Verification Progress and Rejection Getters
  get progressPercentage(): number {
    if (this.status === 'Approved' || this.status === 'Active') return 100;
    const uploaded = this.checklist?.uploadedCount || 0;
    const total = this.checklist?.totalRequired || this.checklist?.requirements?.length || 1;
    return Math.min(100, Math.round((uploaded / total) * 100));
  }

  get rejectedDocuments(): MerchantDocumentRequirementItemDto[] {
    return this.checklist?.requirements?.filter(
      (r) => r.existingDocument?.status === 'Rejected'
    ) || [];
  }

  get hasRejectedDocuments(): boolean {
    return this.rejectedDocuments.length > 0;
  }

  // Dynamic Document Search & Filter State
  protected docSearchQuery = '';
  protected docFilterTab: 'all' | 'missing' | 'uploaded' | 'verified' = 'all';

  get filteredRequirements(): MerchantDocumentRequirementItemDto[] {
    const list = this.checklist?.requirements || [];
    const query = this.docSearchQuery.trim().toLowerCase();

    return list.filter((r) => {
      // 1. Filter Tab
      if (this.docFilterTab === 'missing') {
        if (r.existingDocument && r.existingDocument.status !== 'Rejected') return false;
      } else if (this.docFilterTab === 'uploaded') {
        if (!r.existingDocument || r.existingDocument.status === 'Rejected') return false;
      } else if (this.docFilterTab === 'verified') {
        if (r.existingDocument?.status !== 'Verified') return false;
      }

      // 2. Search Query
      if (query) {
        const titleMatch = r.title.toLowerCase().includes(query);
        const descMatch = (r.description || '').toLowerCase().includes(query);
        const fileMatch = (r.existingDocument?.fileName || '').toLowerCase().includes(query);
        return titleMatch || descMatch || fileMatch;
      }

      return true;
    });
  }

  get missingCount(): number {
    return (this.checklist?.requirements || []).filter(
      (r) => !r.existingDocument || r.existingDocument.status === 'Rejected'
    ).length;
  }

  get verifiedCount(): number {
    return (this.checklist?.requirements || []).filter(
      (r) => r.existingDocument?.status === 'Verified'
    ).length;
  }

  get pendingReviewCount(): number {
    return (this.checklist?.requirements || []).filter(
      (r) => r.existingDocument && r.existingDocument.status === 'Pending'
    ).length;
  }

  setDocFilter(filter: 'all' | 'missing' | 'uploaded' | 'verified'): void {
    this.docFilterTab = filter;
  }

  getDocumentCategory(docType: string): { icon: string; category: string; badgeColor: string; bgTint: string } {
    const norm = (docType || '').replace(/[-_ ]/g, '').toLowerCase();
    if (norm.includes('tin') || norm.includes('tax')) {
      return { icon: 'tax', category: 'Tax & Revenue', badgeColor: '#0284c7', bgTint: 'rgba(2, 132, 199, 0.08)' };
    }
    if (norm.includes('license') || norm.includes('trade')) {
      return { icon: 'license', category: 'Commercial License', badgeColor: '#059669', bgTint: 'rgba(5, 150, 105, 0.08)' };
    }
    if (norm.includes('id') || norm.includes('passport')) {
      return { icon: 'id', category: 'Identity & Director', badgeColor: '#7c3aed', bgTint: 'rgba(124, 58, 237, 0.08)' };
    }
    if (norm.includes('memorandum') || norm.includes('article') || norm.includes('registration')) {
      return { icon: 'legal', category: 'Entity Constitution', badgeColor: '#ea580c', bgTint: 'rgba(234, 88, 12, 0.08)' };
    }
    if (norm.includes('resolution') || norm.includes('board')) {
      return { icon: 'resolution', category: 'Corporate Governance', badgeColor: '#d97706', bgTint: 'rgba(217, 119, 6, 0.08)' };
    }
    return { icon: 'document', category: 'Compliance Document', badgeColor: '#475569', bgTint: 'rgba(71, 85, 105, 0.08)' };
  }

  reuploadDocument(docType: string): void {
    this.openUploadModal(docType);
  }

  get isSubmittedOrApproved(): boolean {
    return this.status === 'Submitted' ||
           this.status === 'UnderReview' ||
           this.status === 'Approved' ||
           this.status === 'Active' ||
           this.status === 'Restricted' ||
           this.status === 'Suspended';
  }

  // Onboarding awareness state
  protected isOnboarding = false;

  ngOnInit(): void {
    this.route.queryParams.subscribe((params) => {
      this.isOnboarding = params['onboarding'] === '1';
      const tab = params['tab'];
      if (tab === 'kyc' || tab === 'status' || tab === 'business' || tab === 'history' || tab === 'settlement' || tab === 'settlement-account') {
        this.activeTab = (tab === 'settlement-account' ? 'settlement' : tab) as AccountSubtab;
        if (tab === 'history') {
          this.loadAuditLogs();
        }
      }
    });

    this.loadAllAccountData();
    if (!this.auth.isDemo() && typeof window !== 'undefined') {
      window.addEventListener('focus', this.onAccountFocus);
      document.addEventListener('visibilitychange', this.onAccountVisibilityChange);
      this.checklistRefreshTimer = window.setInterval(() => {
        if (document.visibilityState === 'visible') this.refreshChecklist();
      }, 30000);
    }
  }

  setTab(tab: AccountSubtab): void {
    this.activeTab = tab;
    this.errorMessage = null;
    if (tab === 'history' && this.auditLogs.length === 0) {
      this.loadAuditLogs();
    }
  }

  loadAuditLogs(page = this.auditLogPage): void {
    this.auditLogPage = Math.max(1, page);
    this.loadingAuditLogs = true;
    this.auditLogsError = null;
    this.auditLogs = [];

    if (this.auth.isDemo()) {
      this.loadDemoAuditLogs();
      this.auditLogTotalCount = this.auditLogs.length;
      this.auditLogTotalPages = Math.ceil(this.auditLogTotalCount / this.auditLogPageSize);
      this.loadingAuditLogs = false;
      return;
    }

    this.api.get<PagedResult<MerchantAuditLogDto>>('merchants/me/audit-logs', { page: this.auditLogPage }).subscribe({
      next: (res) => {
        this.loadingAuditLogs = false;
        this.auditLogs = res.data?.items ?? [];
        this.auditLogPage = res.data?.page ?? this.auditLogPage;
        this.auditLogTotalCount = res.data?.totalCount ?? 0;
        this.auditLogTotalPages = res.data?.totalPages ?? 0;
      },
      error: (err) => {
        this.loadingAuditLogs = false;
        this.auditLogsError = ApiService.errorMessage(err);
      }
    });
  }

  previousAuditPage(): void {
    if (!this.loadingAuditLogs && this.auditLogPage > 1) {
      this.loadAuditLogs(this.auditLogPage - 1);
    }
  }

  nextAuditPage(): void {
    if (!this.loadingAuditLogs && this.auditLogPage < this.auditLogTotalPages) {
      this.loadAuditLogs(this.auditLogPage + 1);
    }
  }

  goToAuditPage(page: number): void {
    if (!this.loadingAuditLogs && page >= 1 && page <= this.auditLogTotalPages && page !== this.auditLogPage) {
      this.loadAuditLogs(page);
    }
  }

  private loadDemoAuditLogs(): void {
    this.auditLogs = [
      {
        id: '1',
        merchantId: this.merchantId || '00000000-0000-0000-0000-000000000000',
        actorUserId: null,
        actorEmail: this.auth.user()?.email || 'test1@merchant.et',
        actionType: 'SettlementAccountUpdated',
        fieldName: 'SettlementAccount',
        oldValue: 'Commercial Bank of Ethiopia (**** 1029)',
        newValue: 'Commercial Bank of Ethiopia (**** 5678)',
        ipAddress: '127.0.0.1',
        reason: 'Bank details updated; 24-hour verification hold applied for security compliance.',
        createdAtUtc: new Date(Date.now() - 3600000 * 2).toISOString()
      },
      {
        id: '2',
        merchantId: this.merchantId || '00000000-0000-0000-0000-000000000000',
        actorUserId: null,
        actorEmail: this.auth.user()?.email || 'test1@merchant.et',
        actionType: 'ContactUpdated',
        fieldName: 'SupportPhone',
        oldValue: '+251 911 000 000',
        newValue: '+251 913 040 250',
        ipAddress: '127.0.0.1',
        reason: 'Operational SupportPhone updated by merchant.',
        createdAtUtc: new Date(Date.now() - 86400000).toISOString()
      },
      {
        id: '3',
        merchantId: this.merchantId || '00000000-0000-0000-0000-000000000000',
        actorUserId: null,
        actorEmail: this.auth.user()?.email || 'test1@merchant.et',
        actionType: 'ApplicationSubmitted',
        fieldName: 'Status',
        oldValue: 'Draft',
        newValue: 'Submitted',
        ipAddress: '127.0.0.1',
        reason: 'Initial merchant onboarding application submitted for compliance verification.',
        createdAtUtc: new Date(Date.now() - 86400000 * 3).toISOString()
      }
    ];
  }

  formatActionType(action: string | null | undefined): string {
    if (!action) return 'Update';
    const trimmed = action.trim();
    if (trimmed === 'API_KEY_REGENERATED') return 'API Key Regenerated';
    if (trimmed === 'API_KEY_CREATED') return 'API Key Created';
    if (trimmed === 'API_KEY_REVOKED') return 'API Key Revoked';
    if (trimmed === 'SettlementAccountUpdated') return 'Settlement Bank Updated';
    if (trimmed === 'SettlementAccountCreated') return 'Settlement Bank Added';
    if (trimmed === 'ContactUpdated') return 'Contact Details Updated';
    if (trimmed === 'ApplicationSubmitted') return 'Application Submitted';
    if (trimmed === 'DocumentUploaded') return 'Document Uploaded';
    if (trimmed === 'DocumentReplaced') return 'Document Replaced';
    if (trimmed === 'StatusChanged') return 'Status Changed';
    return trimmed
      .replace(/_/g, ' ')
      .replace(/([a-z])([A-Z])/g, '$1 $2')
      .replace(/\b\w/g, (c) => c.toUpperCase());
  }

  getActionCategory(action: string | null | undefined): string {
    const act = (action || '').toLowerCase();
    if (act.includes('api_key') || act.includes('key')) return 'key';
    if (act.includes('settlement') || act.includes('bank')) return 'bank';
    if (act.includes('contact') || act.includes('profile')) return 'contact';
    if (act.includes('document') || act.includes('kyc')) return 'document';
    if (act.includes('application') || act.includes('status')) return 'status';
    return 'default';
  }

  get canEditContactInfo(): boolean {
    return this.auth.isDemo() || this.auth.isMerchantOwner() || this.auth.hasPermission('merchant.settings.manage');
  }

  saveContactInfo(): void {
    if (!this.canEditContactInfo) {
      this.errorMessage = 'You do not have permission to update contact details. Store Settings permission is required.';
      return;
    }
    this.savingContactInfo = true;
    this.errorMessage = null;
    this.contactInfoSuccess = null;

    const payload: UpdateMerchantContactRequest = {
      tradeName: this.tradeName.trim() || null,
      supportPhone: this.supportPhone.trim() || null,
      supportEmail: this.supportEmail.trim() || null,
      physicalAddress: this.physicalAddress.trim() || null,
      website: this.website.trim() || null
    };

    if (this.auth.isDemo()) {
      setTimeout(() => {
        this.savingContactInfo = false;
        this.contactInfoSuccess = 'Contact details saved successfully. Operational profile updated.';
        this.loadDemoAuditLogs();
        setTimeout(() => {
          this.contactInfoSuccess = null;
        }, 5000);
      }, 600);
      return;
    }

    this.api.patch<MerchantDto>('merchants/me/contact-info', payload).subscribe({
      next: (res) => {
        this.savingContactInfo = false;
        this.contactInfoSuccess = 'Contact details saved successfully. Operational profile updated.';
        if (res.data) {
          this.populateMerchantInfo(res.data);
        }
        this.loadAuditLogs();
        setTimeout(() => {
          this.contactInfoSuccess = null;
        }, 5000);
      },
      error: (err) => {
        this.savingContactInfo = false;
        this.errorMessage = ApiService.errorMessage(err);
      }
    });
  }

  loadAllAccountData(): void {
    if (this.auth.isDemo()) {
      this.loadDemoData();
      this.loading = false;
      return;
    }

    this.loading = true;
    this.errorMessage = null;

    // 1. Fetch Merchant Application & Profile Info (shared with AuthService so a
    // login that lands here doesn't trigger a second GET /merchants/me)
    this.auth.refreshMerchantStatus().subscribe((merchant) => {
      if (merchant) {
        this.populateMerchantInfo(merchant);
      } else {
        this.loadDemoFallbackMerchant();
      }
    });

    // 2. Fetch the current KYC checklist. Real merchant errors must not show demo data.
    this.refreshChecklist(true);

    // 2b. Fetch dynamic Document Types configured in Admin via backend
    this.api.get<MerchantDocumentTypeInfoDto[]>('merchants/document-types').subscribe({
      next: (res) => {
        if (res.data && res.data.length > 0) {
          this.documentTypes = res.data.map((d) => ({
            value: d.code,
            label: d.name,
            desc: d.description || '',
            allowedExtensions: d.allowedExtensions,
            allowedMimeTypes: d.allowedMimeTypes,
            maxFileSizeBytes: d.maxFileSizeBytes
          }));
        }
      },
      error: () => {}
    });

    // 3. Fetch Settlement Bank Account (pre-loaded synchronously/concurrently for instant tab display)
    this.loadSettlementAccount();
  }

  private refreshChecklist(initialLoad = false): void {
    if (this.auth.isDemo()) {
      this.loadDemoChecklist();
      if (initialLoad) this.loading = false;
      return;
    }
    if (this.checklistRefreshInProgress) return;
    this.checklistRefreshInProgress = true;

    this.api.get<MerchantKybChecklistDto>('merchants/me/documents/checklist').subscribe({
      next: (res) => {
        this.checklistRefreshInProgress = false;
        if (res.data) {
          this.checklist = res.data;
          this.checklistRefreshError = null;
          this.syncDocumentTypesFromChecklist();
        } else {
          this.checklistRefreshError = 'The document checklist returned no data. Refresh the page or try again.';
        }
        if (initialLoad) this.loading = false;
      },
      error: () => {
        this.checklistRefreshInProgress = false;
        this.checklistRefreshError = 'Could not refresh your document checklist. The displayed statuses may be out of date.';
        if (initialLoad) this.loading = false;
      }
    });
  }

  private syncDocumentTypesFromChecklist(): void {
    if (this.checklist?.requirements && this.checklist.requirements.length > 0) {
      this.documentTypes = this.checklist.requirements.map((r) => ({
        value: r.documentType,
        label: r.title,
        desc: r.description || '',
        allowedExtensions: r.allowedExtensions,
        allowedMimeTypes: r.allowedMimeTypes,
        maxFileSizeBytes: r.maxFileSizeBytes
      }));
    }
  }

  private populateMerchantInfo(dto: MerchantDto): void {
    this.merchant = dto;
    this.merchantId = dto.id;
    this.legalName = dto.legalName || '';
    this.tradeName = dto.tradeName || dto.legalName || '';
    this.legalEntityType = this.parseLegalEntityType(dto.legalEntityType);
    this.registrationNumber = dto.registrationNumber || '';
    this.tin = dto.tin || '';
    this.businessSector = dto.businessSector || 'Retail & Consumer Goods';
    this.physicalAddress = dto.physicalAddress || '';
    this.supportPhone = dto.supportPhone || this.auth.user()?.phone || '';
    this.supportEmail = dto.supportEmail || this.auth.user()?.email || '';
    this.website = dto.website || '';
    this.status = dto.status || 'Draft';
    this.organizationName = dto.organizationName || null;

    try {
      sessionStorage.setItem(REGISTERED_MERCHANT_STORAGE_KEY, JSON.stringify(dto));
    } catch {}
  }

  private loadDemoFallbackMerchant(): void {
    try {
      const cached = sessionStorage.getItem(REGISTERED_MERCHANT_STORAGE_KEY);
      if (cached) {
        const dto = JSON.parse(cached) as MerchantDto;
        this.populateMerchantInfo(dto);
        return;
      }
    } catch {}

    const user = this.auth.user();
    this.merchantId = '4f91e32d-8b2c-47ea-9c02-e2b204918e93';
    this.legalName = 'Abyssinia Commerce Group PLC';
    this.tradeName = 'Abyssinia Retail';
    this.legalEntityType = LegalEntityType.PrivateLimitedCompany;
    this.registrationNumber = 'AA/BOLE/10293/2016';
    this.tin = '0019283746';
    this.businessSector = 'Retail & Consumer Goods';
    this.physicalAddress = 'Bole Sub-City, Woreda 03, Addis Ababa, Ethiopia';
    this.supportPhone = user?.phone || '+251 911 223 344';
    this.supportEmail = user?.email || 'compliance@abyssinia.et';
    this.status = 'Draft';
    this.organizationName = 'Abyssinia Holding Ltd.';
  }

  private loadDemoData(): void {
    this.loadDemoFallbackMerchant();
    this.loadDemoChecklist();
  }

  private loadDemoChecklist(): void {
    this.checklist = {
      merchantId: this.merchantId || '00000000-0000-0000-0000-000000000000',
      legalEntityType: this.legalEntityType,
      verificationStatus: this.status,
      totalRequired: 3,
      uploadedCount: 2,
      verifiedCount: 1,
      canSubmitForVerification: false,
      requirements: [
        {
          documentType: 'TinCertificate',
          title: 'TIN Registration Certificate / TIN Number',
          description: 'Official Taxpayer Identification Number (TIN) certificate issued by the Ministry of Revenues.',
          isMandatory: true,
          existingDocument: null,
          allowedExtensions: ['pdf'],
          allowedMimeTypes: ['application/pdf'],
          maxFileSizeBytes: 10 * 1024 * 1024
        },
        {
          documentType: 'BusinessLicense',
          title: 'Principal Business License',
          description: 'Current, renewed commercial license for the active fiscal year.',
          isMandatory: true,
          allowedExtensions: ['pdf'],
          allowedMimeTypes: ['application/pdf'],
          maxFileSizeBytes: 10 * 1024 * 1024,
          existingDocument: {
            id: 'doc-license',
            merchantId: this.merchantId,
            documentType: 'BusinessLicense',
            documentTitle: 'Principal Business License',
            fileName: 'Trade_License_2016.pdf',
            fileSizeBytes: 1840000,
            mimeType: 'application/pdf',
            status: 'Pending',
            remark: 'Under compliance verification.',
            createdAtUtc: new Date(Date.now() - 86400000 * 1).toISOString()
          }
        },
        {
          documentType: 'CommercialRegistration',
          title: 'Commercial Registration Certificate',
          description: 'Official registration certificate issued by the Ministry of Trade & Regional Integration.',
          isMandatory: true,
          allowedExtensions: ['pdf'],
          allowedMimeTypes: ['application/pdf'],
          maxFileSizeBytes: 10 * 1024 * 1024,
          existingDocument: {
            id: 'doc-reg',
            merchantId: this.merchantId,
            documentType: 'CommercialRegistration',
            documentTitle: 'Commercial Registration Certificate',
            fileName: 'Commercial_Registration_Cert.pdf',
            fileSizeBytes: 2450000,
            mimeType: 'application/pdf',
            status: 'Verified',
            verifiedAtUtc: new Date(Date.now() - 86400000 * 3).toISOString(),
            remark: 'Verified with MOTRI national database.',
            createdAtUtc: new Date(Date.now() - 86400000 * 5).toISOString()
          }
        }
      ],
      additionalDocuments: []
    };
  }

  onLegalNameChange(): void {
    if (!this.tradeName.trim()) {
      this.tradeName = this.legalName;
    }
  }

  // Save Business Information (Draft)
  saveBusinessInfo(silent = false): void {
    if (!this.legalName.trim()) {
      this.errorMessage = 'Registered legal entity name is required.';
      return;
    }

    if (!this.isTinValid()) {
      this.errorMessage = 'Taxpayer Identification Number (TIN) must be exactly 10 digits.';
      return;
    }

    this.savingBusinessInfo = true;
    this.errorMessage = null;
    this.successMessage = null;

    const payload: UpdateMerchantApplicationRequest = {
      legalName: this.legalName.trim(),
      tradeName: this.tradeName.trim() || this.legalName.trim(),
      legalEntityType: this.legalEntityType,
      tin: this.tin.trim() || null,
      registrationNumber: this.registrationNumber.trim() || null,
      businessSector: this.businessSector.trim() || null,
      physicalAddress: this.physicalAddress.trim() || null,
      supportPhone: this.supportPhone.trim() || null,
      supportEmail: this.supportEmail.trim() || null,
      website: this.website.trim() || null,
      submitForReview: false
    };

    if (this.auth.isDemo()) {
      this.savingBusinessInfo = false;
      if (!silent) {
        this.successMessage = 'Business information saved successfully.';
        setTimeout(() => (this.successMessage = null), 4000);
      }
      return;
    }

    this.api.put<MerchantDto>('merchants/me/application', payload).subscribe({
      next: (res) => {
        this.savingBusinessInfo = false;
        if (res.data) {
          this.populateMerchantInfo(res.data);
        }
        if (!silent) {
          this.successMessage = 'Business information saved successfully.';
          setTimeout(() => (this.successMessage = null), 4000);
        }
      },
      error: (err) => {
        this.savingBusinessInfo = false;
        this.errorMessage = ApiService.errorMessage(err);
      }
    });
  }

  // Save & Proceed directly to KYC Tab
  saveAndProceedToKyc(): void {
    if (!this.legalName.trim()) {
      this.errorMessage = 'Registered legal entity name is required before proceeding.';
      return;
    }
    if (!this.isTinValid()) {
      this.errorMessage = 'Taxpayer Identification Number (TIN) must be exactly 10 digits.';
      return;
    }
    this.saveBusinessInfo(true);
    this.setTab('kyc');
  }

  // Validation & Modal State
  protected submittedAttempted = false;
  protected showConfirmSubmitModal = false;
  protected showValidationModal = false;
  protected validationErrors: AccountValidationError[] = [];
  protected showDeleteConfirmModal = false;
  protected documentToDelete: MerchantDocumentDto | null = null;

  isSupportEmailValid(): boolean {
    if (!this.supportEmail || !this.supportEmail.trim()) return true;
    const emailRegex = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
    return emailRegex.test(this.supportEmail.trim());
  }

  isTinValid(): boolean {
    if (!this.tin || !this.tin.trim()) return true;
    return /^\d{10}$/.test(this.tin.trim());
  }

  handleValidationErrorAction(err: AccountValidationError): void {
    this.showValidationModal = false;
    if (err.docType) {
      this.setTab('kyc');
      this.openUploadModal(err.docType);
    } else {
      this.setTab(err.tab);
    }
  }

  closeValidationModal(): void {
    this.showValidationModal = false;
  }

  closeConfirmSubmitModal(): void {
    this.showConfirmSubmitModal = false;
  }

  getLegalEntityTypeLabel(val: LegalEntityType): string {
    const found = this.legalEntityTypes.find((t) => t.value === val);
    return found ? found.label : (val ? String(val) : 'Private Limited Company (PLC)');
  }

  private parseLegalEntityType(val: any): LegalEntityType {
    if (!val) return LegalEntityType.PrivateLimitedCompany;
    if (Object.values(LegalEntityType).includes(val as LegalEntityType)) {
      return val as LegalEntityType;
    }
    const num = typeof val === 'number' ? val : parseInt(val, 10);
    if (!isNaN(num)) {
      const all = Object.values(LegalEntityType);
      if (num >= 0 && num < all.length) {
        return all[num];
      }
    }
    return LegalEntityType.PrivateLimitedCompany;
  }

  getAttachedDocuments(): Array<{ title: string; fileName: string; size: string }> {
    if (!this.checklist?.requirements) return [];
    return this.checklist.requirements
      .filter((r) => !!r.existingDocument)
      .map((r) => ({
        title: r.title,
        fileName: r.existingDocument!.fileName || 'Uploaded File',
        size: this.formatFileSize(r.existingDocument!.fileSizeBytes)
      }));
  }

  reapplyForVerification(): void {
    this.applyForVerification();
  }

  // Apply & Submit Entire Application for Verification
  applyForVerification(): void {
    this.submittedAttempted = true;
    this.errorMessage = null;
    this.validationErrors = [];

    // 1. Validate Business Information Fields
    if (!this.legalName.trim()) {
      this.validationErrors.push({
        title: 'Registered Legal Entity Name Missing',
        description: 'Official registered entity name as stated on your business license.',
        tab: 'business',
        actionText: 'Enter Legal Name'
      });
    }

    if (!this.tradeName.trim()) {
      this.validationErrors.push({
        title: 'Trade / Brand Name Missing',
        description: 'Operating or merchant brand name displayed to customers.',
        tab: 'business',
        actionText: 'Enter Trade Name'
      });
    }

    if (!this.isSupportEmailValid()) {
      this.validationErrors.push({
        title: 'Invalid Support Email',
        description: 'Please provide a valid support email address (e.g. support@domain.com).',
        tab: 'business',
        actionText: 'Fix Email'
      });
    }

    if (!this.isTinValid()) {
      this.validationErrors.push({
        title: 'Invalid TIN Format',
        description: 'Taxpayer Identification Number (TIN) must be exactly 10 digits (e.g. 0012345678).',
        tab: 'business',
        actionText: 'Fix TIN'
      });
    }

    // 2. Validate the 3 Required KYC Documents
    const missingDocs = this.checklist?.requirements?.filter(
      (r) => r.isMandatory && (!r.existingDocument || r.existingDocument.status === 'Rejected')
    ) || [];

    for (const doc of missingDocs) {
      this.validationErrors.push({
        title: `${doc.title} Missing`,
        description: doc.description || 'Mandatory regulatory document required for compliance verification.',
        tab: 'kyc',
        docType: doc.documentType,
        actionText: 'Upload File'
      });
    }

    // 3. If there are validation errors, display in-UI error modal & alert
    if (this.validationErrors.length > 0) {
      this.errorMessage = `Please complete the ${this.validationErrors.length} required item(s) before submitting your application.`;
      this.showValidationModal = true;
      return;
    }

    // 4. All validations passed - open clean in-UI confirmation modal
    this.showConfirmSubmitModal = true;
  }

  confirmSubmitApplication(): void {
    this.showConfirmSubmitModal = false;
    this.submittingApplication = true;
    this.errorMessage = null;

    const payload: UpdateMerchantApplicationRequest = {
      legalName: this.legalName.trim(),
      tradeName: this.tradeName.trim() || this.legalName.trim(),
      legalEntityType: this.legalEntityType,
      tin: this.tin.trim() || null,
      registrationNumber: this.registrationNumber.trim() || null,
      businessSector: this.businessSector.trim() || null,
      physicalAddress: this.physicalAddress.trim() || null,
      supportPhone: this.supportPhone.trim() || null,
      supportEmail: this.supportEmail.trim() || null,
      website: this.website.trim() || null,
      submitForReview: true
    };

    if (this.auth.isDemo()) {
      setTimeout(() => {
        this.submittingApplication = false;
        this.status = 'Submitted';
        if (this.checklist) {
          this.checklist.verificationStatus = 'Submitted';
        }
        this.successMessage = 'Application submitted successfully! Your account verification status is now Submitted.';
        this.setTab('status');
      }, 700);
      return;
    }

    this.api.put<MerchantDto>('merchants/me/application', payload).subscribe({
      next: (res) => {
        this.submittingApplication = false;
        if (res.data) {
          this.populateMerchantInfo(res.data);
        } else {
          this.status = 'Submitted';
        }
        this.successMessage = 'Merchant application & regulatory documents successfully submitted for compliance verification!';
        this.setTab('status');
        this.loadAllAccountData();
      },
      error: (err) => {
        this.submittingApplication = false;
        this.errorMessage = ApiService.errorMessage(err);
      }
    });
  }

  get selectedDocTitle(): string {
    if (!this.selectedDocType) return 'Document';
    const req = this.checklist?.requirements?.find(
      (r) => r.documentType.toLowerCase() === this.selectedDocType.toLowerCase()
    );
    if (req?.title) return req.title;
    const opt = this.documentTypes.find(
      (d) => d.value.toLowerCase() === this.selectedDocType.toLowerCase()
    );
    if (opt?.label) return opt.label;
    return this.selectedDocType;
  }

  get selectedDocRequirement(): MerchantDocumentRequirementItemDto | undefined {
    if (!this.selectedDocType) return undefined;
    const target = this.selectedDocType.toLowerCase().replace(/[-_ ]/g, '');
    return this.checklist?.requirements?.find((r) => {
      const code = r.documentType.toLowerCase().replace(/[-_ ]/g, '');
      const title = (r.title || '').toLowerCase().replace(/[-_ ]/g, '');
      return code === target || title === target ||
        (code.includes('article') && target.includes('article')) ||
        (code.includes('trade') && target.includes('trade')) ||
        (code.includes('license') && target.includes('license')) ||
        (code.includes('tin') && target.includes('tin')) ||
        (code.includes('id') && target.includes('id'));
    });
  }

  get selectedDocTypeOption(): DocumentTypeOption | undefined {
    if (!this.selectedDocType) return undefined;
    const target = this.selectedDocType.toLowerCase().replace(/[-_ ]/g, '');
    return this.documentTypes.find((d) => {
      const val = d.value.toLowerCase().replace(/[-_ ]/g, '');
      const label = (d.label || '').toLowerCase().replace(/[-_ ]/g, '');
      return val === target || label === target ||
        (val.includes('article') && target.includes('article')) ||
        (val.includes('trade') && target.includes('trade')) ||
        (val.includes('license') && target.includes('license')) ||
        (val.includes('tin') && target.includes('tin')) ||
        (val.includes('id') && target.includes('id'));
    });
  }

  get currentAllowedExtensions(): string[] {
    const req = this.selectedDocRequirement;
    if (req?.allowedExtensions && req.allowedExtensions.length > 0) {
      return req.allowedExtensions;
    }
    const opt = this.selectedDocTypeOption;
    if (opt?.allowedExtensions && opt.allowedExtensions.length > 0) {
      return opt.allowedExtensions;
    }
    const name = (req?.title || opt?.label || this.selectedDocType || '').toLowerCase();
    if (name.includes('id') || name.includes('passport') || name.includes('photo')) {
      return ['.pdf', '.jpg', '.png'];
    }
    return ['.pdf'];
  }

  get currentMaxFileSizeBytes(): number {
    const req = this.selectedDocRequirement;
    if (req?.maxFileSizeBytes && req.maxFileSizeBytes > 0) {
      return req.maxFileSizeBytes;
    }
    const opt = this.selectedDocTypeOption;
    if (opt?.maxFileSizeBytes && opt.maxFileSizeBytes > 0) {
      return opt.maxFileSizeBytes;
    }
    return 10 * 1024 * 1024;
  }

  get formattedAllowedExtensions(): string {
    return this.formatExtensions(this.currentAllowedExtensions);
  }

  formatExtensions(exts?: string[]): string {
    if (!exts || exts.length === 0) return 'PDF';
    return exts
      .map((ext) => (ext.startsWith('.') ? ext.substring(1).toUpperCase() : ext.toUpperCase()))
      .join(', ');
  }

  get currentAcceptAttribute(): string {
    return this.currentAllowedExtensions
      .map((ext) => (ext.startsWith('.') ? ext.toLowerCase() : `.${ext.toLowerCase()}`))
      .join(',');
  }

  // KYC Upload Modal Methods
  openUploadModal(preferredDocType?: string): void {
    if (this.isSubmittedOrApproved) {
      const targetDocType = preferredDocType || this.selectedDocType;
      const match = this.checklist?.requirements?.find((r) => r.documentType === targetDocType);
      if (!match || (match.existingDocument && match.existingDocument.status !== 'Rejected')) {
        this.errorMessage = 'Compliance documents are locked and cannot be changed while verification is in progress.';
        setTimeout(() => (this.errorMessage = null), 5000);
        return;
      }
    }

    this.uploadError = null;
    this.selectedFile = null;
    this.uploadRemark = '';
    this.uploadExpiresAt = '';

    if (preferredDocType) {
      this.selectedDocType = preferredDocType;
    } else {
      const firstMissing = this.checklist?.requirements?.find(
        (r) => r.isMandatory && (!r.existingDocument || r.existingDocument.status === 'Rejected')
      );
      this.selectedDocType = firstMissing ? firstMissing.documentType : this.documentTypes[0].value;
    }

    this.showUploadModal = true;
  }

  closeUploadModal(): void {
    this.showUploadModal = false;
    this.selectedFile = null;
    this.uploadError = null;
  }

  onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    if (input.files && input.files.length > 0) {
      this.setFile(input.files[0]);
    }
  }

  onDragOver(event: DragEvent): void {
    event.preventDefault();
    event.stopPropagation();
  }

  onFileDropped(event: DragEvent): void {
    event.preventDefault();
    event.stopPropagation();
    if (event.dataTransfer?.files && event.dataTransfer.files.length > 0) {
      this.setFile(event.dataTransfer.files[0]);
    }
  }

  private setFile(file: File): void {
    this.uploadError = null;
    const maxBytes = this.currentMaxFileSizeBytes;
    const validExtensions = this.currentAllowedExtensions.map((e) =>
      e.startsWith('.') ? e.toLowerCase() : `.${e.toLowerCase()}`
    );

    const ext = file.name.substring(file.name.lastIndexOf('.')).toLowerCase();
    if (!validExtensions.includes(ext)) {
      this.uploadError = `Invalid file format for "${this.selectedDocTitle}". Only [${this.formattedAllowedExtensions}] files are accepted.`;
      this.selectedFile = null;
      return;
    }

    if (file.size > maxBytes) {
      this.uploadError = `File size exceeds the ${this.formatFileSize(maxBytes)} limit for "${this.selectedDocTitle}". Please choose a smaller file.`;
      this.selectedFile = null;
      return;
    }

    this.selectedFile = file;
  }

  submitUpload(): void {
    if (this.isSubmittedOrApproved) {
      const match = this.checklist?.requirements?.find((r) => r.documentType === this.selectedDocType);
      if (!match || (match.existingDocument && match.existingDocument.status !== 'Rejected')) {
        this.uploadError = 'Documents cannot be uploaded or replaced while your application is submitted for verification.';
        return;
      }
    }

    if (!this.selectedFile) {
      this.uploadError = 'Please select a file to upload.';
      return;
    }

    if (!this.selectedDocType) {
      this.uploadError = 'Please select a document type.';
      return;
    }

    if (this.auth.isDemo()) {
      this.uploadDemoDocument();
      return;
    }

    this.uploading = true;
    this.uploadError = null;

    const formData = new FormData();
    formData.append('documentType', this.selectedDocType);
    formData.append('file', this.selectedFile);
    if (this.uploadRemark.trim()) {
      formData.append('remark', this.uploadRemark.trim());
    }
    if (this.uploadExpiresAt) {
      formData.append('expiresAtUtc', new Date(this.uploadExpiresAt).toISOString());
    }

    this.api.post<MerchantDocumentDto>('merchants/me/documents', formData).subscribe({
      next: (res) => {
        this.uploading = false;
        this.closeUploadModal();
        this.successMessage = `Document "${res.data?.documentTitle || this.selectedDocType}" uploaded successfully.`;
        setTimeout(() => (this.successMessage = null), 5000);
        this.loadAllAccountData();
      },
      error: (err) => {
        this.uploading = false;
        this.uploadError = ApiService.errorMessage(err);
      }
    });
  }

  private uploadDemoDocument(): void {
    const fakeId = `demo-${Date.now()}`;
    const rawExt = this.selectedFile?.name?.includes('.')
      ? '.' + this.selectedFile.name.split('.').pop()
      : '.pdf';
    const computedFileName = `${this.selectedDocTitle}${rawExt.toLowerCase()}`;
    const newDoc: MerchantDocumentDto = {
      id: fakeId,
      merchantId: this.merchantId || '00000000-0000-0000-0000-000000000000',
      documentType: this.selectedDocType,
      documentTitle: this.selectedDocTitle,
      fileName: computedFileName,
      fileSizeBytes: this.selectedFile?.size || 1024000,
      mimeType: this.selectedFile?.type || 'application/pdf',
      status: 'Pending',
      verifiedAtUtc: null,
      expiresAtUtc: this.uploadExpiresAt || null,
      remark: this.uploadRemark || null,
      createdAtUtc: new Date().toISOString()
    };

    if (this.checklist) {
      const match = this.checklist.requirements.find((r) => r.documentType === this.selectedDocType);
      if (match) {
        match.existingDocument = newDoc;
      }
      this.checklist.uploadedCount = this.checklist.requirements.filter(
        (r) => r.isMandatory && r.existingDocument
      ).length;
      this.checklist.canSubmitForVerification = this.checklist.uploadedCount >= this.checklist.totalRequired;
    }

    this.uploading = false;
    this.closeUploadModal();
    this.successMessage = `Document "${newDoc.documentTitle}" uploaded in demo mode.`;
    setTimeout(() => (this.successMessage = null), 5000);
  }

  requestDeleteDocument(doc: MerchantDocumentDto): void {
    if (this.isSubmittedOrApproved) {
      this.errorMessage = 'Compliance documents are locked and cannot be removed once submitted for verification.';
      setTimeout(() => (this.errorMessage = null), 5000);
      return;
    }

    if (doc.status === 'Verified') {
      this.errorMessage = 'Verified regulatory documents cannot be deleted.';
      setTimeout(() => (this.errorMessage = null), 4000);
      return;
    }

    this.documentToDelete = doc;
    this.showDeleteConfirmModal = true;
  }

  cancelDeleteDocument(): void {
    this.showDeleteConfirmModal = false;
    this.documentToDelete = null;
  }

  confirmDeleteDocument(): void {
    const doc = this.documentToDelete;
    this.showDeleteConfirmModal = false;
    this.documentToDelete = null;

    if (!doc) return;

    if (this.auth.isDemo()) {
      if (this.checklist) {
        for (const req of this.checklist.requirements) {
          if (req.existingDocument?.id === doc.id) {
            req.existingDocument = null;
          }
        }
        this.checklist.uploadedCount = Math.max(0, this.checklist.uploadedCount - 1);
        this.checklist.canSubmitForVerification = this.checklist.uploadedCount >= this.checklist.totalRequired;
      }
      this.successMessage = `Document "${doc.documentTitle}" removed.`;
      setTimeout(() => (this.successMessage = null), 4000);
      return;
    }

    this.api.delete(`merchants/me/documents/${doc.id}`).subscribe({
      next: () => {
        this.successMessage = 'Document removed successfully.';
        setTimeout(() => (this.successMessage = null), 4000);
        this.loadAllAccountData();
      },
      error: (err) => {
        this.errorMessage = ApiService.errorMessage(err);
      }
    });
  }

  viewDocument(doc: MerchantDocumentDto): void {
    if (this.auth.isDemo()) {
      this.successMessage = `Demo Mode: Document preview for "${doc.fileName || doc.documentTitle}".`;
      setTimeout(() => (this.successMessage = null), 4000);
      return;
    }

    this.cleanupPreviewUrl();
    this.previewDoc = doc;
    this.previewError = null;
    this.previewLoading = true;
    this.showPreviewModal = true;

    this.api.getBlob(`merchants/me/documents/${doc.id}/file`).subscribe({
      next: (blob) => {
        this.previewLoading = false;
        const mimeType = blob.type || doc.mimeType || this.inferMimeType(doc.fileName ?? undefined);
        const typedBlob = new Blob([blob], { type: mimeType });
        this.previewUrl = URL.createObjectURL(typedBlob);
        this.previewSafeUrl = this.sanitizer.bypassSecurityTrustResourceUrl(this.previewUrl);
        this.previewIsImage = mimeType.startsWith('image/');
        this.previewIsPdf = mimeType === 'application/pdf';
      },
      error: (err) => {
        this.previewLoading = false;
        this.previewError = ApiService.errorMessage(err) || 'Failed to load document file.';
      }
    });
  }

  downloadDocument(doc: MerchantDocumentDto): void {
    this.viewDocument(doc);
  }

  closePreviewModal(): void {
    this.showPreviewModal = false;
    this.cleanupPreviewUrl();
    this.previewDoc = null;
    this.previewError = null;
    this.previewLoading = false;
  }

  downloadCurrentPreview(): void {
    if (!this.previewUrl || !this.previewDoc) return;
    const a = document.createElement('a');
    a.href = this.previewUrl;
    a.download = this.previewDoc.fileName || `${this.previewDoc.documentType || 'document'}.pdf`;
    document.body.appendChild(a);
    a.click();
    document.body.removeChild(a);
  }

  openCurrentPreviewInNewTab(): void {
    if (!this.previewUrl) return;
    window.open(this.previewUrl, '_blank');
  }

  private cleanupPreviewUrl(): void {
    if (this.previewUrl) {
      URL.revokeObjectURL(this.previewUrl);
      this.previewUrl = null;
      this.previewSafeUrl = null;
    }
  }

  private inferMimeType(fileName?: string | null | undefined): string {
    if (!fileName) return 'application/octet-stream';
    const ext = fileName.toLowerCase().split('.').pop();
    switch (ext) {
      case 'pdf': return 'application/pdf';
      case 'png': return 'image/png';
      case 'jpg':
      case 'jpeg': return 'image/jpeg';
      case 'webp': return 'image/webp';
      default: return 'application/octet-stream';
    }
  }

  ngOnDestroy(): void {
    this.cleanupPreviewUrl();
    if (typeof window !== 'undefined') {
      window.removeEventListener('focus', this.onAccountFocus);
      document.removeEventListener('visibilitychange', this.onAccountVisibilityChange);
    }
    if (this.checklistRefreshTimer) clearInterval(this.checklistRefreshTimer);
  }

  copyMerchantId(): void {
    if (!this.merchantId) return;
    navigator.clipboard.writeText(this.merchantId).then(() => {
      this.successMessage = 'Merchant Account ID copied to clipboard!';
      setTimeout(() => (this.successMessage = null), 3000);
    });
  }

  formatFileSize(bytes: number): string {
    if (!bytes || bytes <= 0) return '-';
    if (bytes < 1024) return `${bytes} B`;
    if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
    return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
  }

  // ==========================================
  // SETTLEMENT ACCOUNT TAB METHODS & GETTERS
  // ==========================================
  loadSettlementAccount(force = false): void {
    this.loadSettlementProviders();

    const cached = this.settlementState.account();
    if (cached && !force) {
      this.settlementAccount = cached;
      this.populateSettlementForm(cached);
      this.isSettlementEditing = false;

      // The shell already loaded it moments ago on navigation; skip the duplicate GET.
      if (this.settlementState.isFresh()) {
        this.loadingSettlement = false;
        return;
      }
    }

    this.loadingSettlement = true;
    this.settlementErrorMessage = null;

    this.api.get<SettlementAccountDto>('merchants/me/settlement-account/get').subscribe({
      next: (res) => {
        this.loadingSettlement = false;
        if (res.data) {
          this.settlementAccount = res.data;
          this.settlementState.setAccount(res.data);
          this.populateSettlementForm(res.data);
          this.isSettlementEditing = false;
        } else {
          this.settlementAccount = null;
          this.settlementState.setAccount(null);
          this.selectedSettlementProviderCode = '';
          this.settlementAccountNumber = '';
          this.settlementAccountHolderName = '';
          this.isSettlementEditing = true;
        }
      },
      error: (err) => {
        this.loadingSettlement = false;
        if (err?.status === 404) {
          this.settlementAccount = null;
          this.settlementState.setAccount(null);
          this.selectedSettlementProviderCode = '';
          this.settlementAccountNumber = '';
          this.settlementAccountHolderName = '';
          this.isSettlementEditing = true;
        } else {
          this.settlementErrorMessage = ApiService.errorMessage(err);
        }
      }
    });
  }

  loadSettlementProviders(): void {
    this.loadingSettlementProviders = true;
    this.api.get<ProviderIntegrationDto[]>('admin/provider-integrations').subscribe({
      next: (res) => {
        this.loadingSettlementProviders = false;
        this.settlementProviders = res.data ?? [];
      },
      error: () => {
        this.loadingSettlementProviders = false;
      }
    });
  }

  startSettlementEditing(): void {
    if (!this.canManageSettlementAccount) return;
    if (this.settlementAccount) {
      this.populateSettlementForm(this.settlementAccount);
    }
    this.settlementBankTouched = false;
    this.settlementAccountNumberTouched = false;
    this.settlementAccountHolderTouched = false;
    this.settlementErrorMessage = null;
    this.settlementSuccessMessage = null;
    this.isSettlementEditing = true;
  }

  cancelSettlementEditing(): void {
    if (this.settlementAccount) {
      this.populateSettlementForm(this.settlementAccount);
      this.isSettlementEditing = false;
    }
    this.settlementBankTouched = false;
    this.settlementAccountNumberTouched = false;
    this.settlementAccountHolderTouched = false;
    this.settlementErrorMessage = null;
  }

  toggleShowSettlementAccountNumber(): void {
    this.showSettlementAccountNumber = !this.showSettlementAccountNumber;
  }

  onSettlementBankSelect(value: string): void {
    this.settlementBankTouched = true;
    this.selectedSettlementProviderCode = value;
  }

  getSettlementProviderDisplayName(code?: string | null): string {
    if (!code) return '';
    const match = this.settlementProviders.find(p => p.providerCode.toLowerCase() === code.toLowerCase());
    return match ? match.displayName : (this.settlementAccount?.providerName || this.settlementAccount?.bankName || code);
  }

  onSettlementAccountNumberInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    // Account number must only accept digits and spaces (no alphabets or special characters)
    const cleaned = input.value.replace(/[^0-9 ]/g, '');
    if (input.value !== cleaned) {
      input.value = cleaned;
    }
    this.settlementAccountNumber = cleaned;
  }

  onSettlementAccountNumberBlur(): void {
    this.settlementAccountNumberTouched = true;
  }

  onSettlementAccountHolderInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    // Account holder name only accepts alphabets and characters (spaces, punctuation), not numbers
    const cleaned = input.value.replace(/[0-9]/g, '');
    if (input.value !== cleaned) {
      input.value = cleaned;
    }
    this.settlementAccountHolderName = cleaned;
  }

  onSettlementAccountHolderBlur(): void {
    this.settlementAccountHolderTouched = true;
  }

  get effectiveSettlementBankName(): string {
    return this.getSettlementProviderDisplayName(this.selectedSettlementProviderCode);
  }

  get settlementBankError(): string | null {
    if (!this.settlementBankTouched) return null;
    if (!this.activeSettlementProviders.some(provider => provider.providerCode === this.selectedSettlementProviderCode.trim())) {
      return 'Please select an available commercial bank or provider.';
    }
    return null;
  }

  get settlementAccountNumberError(): string | null {
    if (!this.settlementAccountNumberTouched) return null;
    const val = this.settlementAccountNumber?.trim() || '';
    if (!val) {
      return 'Bank account number is required.';
    }
    if (!/^[0-9 ]+$/.test(val)) {
      return 'Bank account number may only contain digits and spaces.';
    }
    const cleanDigits = val.replace(/\s+/g, '');
    if (cleanDigits.length < 4 || cleanDigits.length > 34) {
      return 'Bank account number must be between 4 and 34 characters.';
    }
    return null;
  }

  get settlementAccountHolderError(): string | null {
    if (!this.settlementAccountHolderTouched) return null;
    const val = this.settlementAccountHolderName?.trim() || '';
    if (!val) {
      return 'Account holder name is required.';
    }
    if (/\d/.test(val)) {
      return 'Account holder name cannot contain numbers (letters and characters only).';
    }
    if (val.length < 2) {
      return 'Account holder name must be at least 2 characters.';
    }
    if (val.length > 200) {
      return 'Account holder name cannot exceed 200 characters.';
    }
    return null;
  }

  get canManageSettlementAccount(): boolean {
    return this.auth.isDemo() || this.auth.isMerchantOwner() || this.auth.hasPermission('merchant.settlement_account.manage');
  }

  get canSaveSettlementAccount(): boolean {
    if (!this.canManageSettlementAccount) return false;
    const bankValid = this.activeSettlementProviders.some(provider => provider.providerCode === this.selectedSettlementProviderCode.trim());
    const num = this.settlementAccountNumber?.trim() || '';
    const numValid = num.length >= 4 && num.length <= 34 && /^[0-9 ]+$/.test(num);
    const holder = this.settlementAccountHolderName?.trim() || '';
    const holderValid = holder.length >= 2 && holder.length <= 200 && !/\d/.test(holder);
    return bankValid && numValid && holderValid && !this.savingSettlement;
  }

  get maskedSettlementAccountNumber(): string {
    const num = this.settlementAccount?.accountNumber || '';
    if (!num) return '';
    if (this.showSettlementAccountNumber) return num;

    const digits = num.replace(/\D/g, '');
    if (digits.length <= 4) return digits;
    const maskedLength = digits.length - 4;
    return `${digits.slice(0, 2)}${'*'.repeat(maskedLength)}${digits.slice(-2)}`;
  }

  saveSettlementAccount(): void {
    if (!this.canManageSettlementAccount) {
      this.settlementErrorMessage = 'You do not have permission to configure settlement bank accounts.';
      return;
    }
    this.settlementBankTouched = true;
    this.settlementAccountNumberTouched = true;
    this.settlementAccountHolderTouched = true;

    if (!this.canSaveSettlementAccount) {
      if (this.settlementBankError) {
        this.settlementErrorMessage = this.settlementBankError;
      } else if (this.settlementAccountNumberError) {
        this.settlementErrorMessage = this.settlementAccountNumberError;
      } else if (this.settlementAccountHolderError) {
        this.settlementErrorMessage = this.settlementAccountHolderError;
      }
      return;
    }

    const payload: UpsertSettlementAccountRequest = {
      providerCode: this.selectedSettlementProviderCode.trim(),
      accountNumber: this.settlementAccountNumber.trim(),
      accountHolderName: this.settlementAccountHolderName.trim(),
      bankName: this.effectiveSettlementBankName
    };

    this.savingSettlement = true;
    this.settlementErrorMessage = null;
    this.settlementSuccessMessage = null;

    this.api.put<SettlementAccountDto>('merchants/me/settlement-account/update', payload).subscribe({
      next: (res) => {
        this.savingSettlement = false;
        if (res.data) {
          this.settlementAccount = res.data;
          this.settlementState.setAccount(res.data);
          this.populateSettlementForm(res.data);
        }
        this.isSettlementEditing = false;
        this.settlementSuccessMessage = 'Settlement bank account saved successfully. Automated disbursements will be directed to this bank account.';
        setTimeout(() => (this.settlementSuccessMessage = null), 5000);
      },
      error: (err) => {
        this.savingSettlement = false;
        this.settlementErrorMessage = ApiService.errorMessage(err);
      }
    });
  }

  private populateSettlementForm(account: SettlementAccountDto): void {
    this.selectedSettlementProviderCode = account.providerCode || account.bankName || '';
    this.settlementAccountNumber = account.accountNumber;
    this.settlementAccountHolderName = account.accountHolderName;
  }
}
