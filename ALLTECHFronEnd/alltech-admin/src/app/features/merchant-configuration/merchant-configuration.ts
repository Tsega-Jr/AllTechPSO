import { Component, OnInit, inject, signal, computed, HostListener } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import Swal from 'sweetalert2';
import {
  MerchantSettingsDto,
  SubmitMerchantSettingsRequest,
  PlatformConfigurationOptionsDto,
  MerchantDocumentRequirementDto,
  DocumentTypeDto,
  AdminMerchantListItemDto
} from '../../shared/models/admin';
import { PagedResult } from '../../shared/models/identity';

interface MerchantRef {
  id: string;
  name: string;
  tradingName?: string | null;
  status?: string;
  riskTier?: string;
}

export interface AllowedExtensionOption {
  key: string;
  label: string;
  extension: string;
}

export const ALLOWED_EXTENSION_OPTIONS: AllowedExtensionOption[] = [
  { key: 'pdf', label: 'PDF ', extension: 'pdf' },
  { key: 'csv', label: 'CSV(excel)', extension: 'csv' },
  { key: 'jpg', label: 'JPG ', extension: 'jpg' },
  { key: 'png', label: 'PNG', extension: 'png' }
];

export const EXTENSION_OPTIONS = ALLOWED_EXTENSION_OPTIONS;

export function inferMimeTypesFromExtensions(extensions: string[] | string): string[] {
  const mimeMap: Record<string, string> = {
    pdf: 'application/pdf',
    csv: 'text/csv',
    jpg: 'image/jpeg',
    jpeg: 'image/jpeg',
    png: 'image/png'
  };

  const exts = Array.isArray(extensions)
    ? extensions.map(s => s.trim().toLowerCase().replace(/^\./, ''))
    : extensions.split(/[,;\s]+/).map(s => s.trim().toLowerCase().replace(/^\./, ''));

  return Array.from(new Set(exts.map(e => mimeMap[e] || `application/${e}`)));
}

export interface DocumentTypeFormErrors {
  name?: string;
  module?: string;
  documentCategory?: string;
  maxFileSizeMb?: string;
  allowedExtensions?: string;
  description?: string;
}

interface DocumentTypeForm {
  name: string;
  module: string;
  documentCategory: string;
  allowedExtensions: string[];
  maxFileSizeMb: string;
  description: string;
  isActive: boolean;
  isRequired: boolean;
}

const emptyDocTypeForm: DocumentTypeForm = {
  name: '',
  module: '',
  documentCategory: '',
  allowedExtensions: [],
  maxFileSizeMb: '',
  description: '',
  isActive: true,
  isRequired: true
};

@Component({
  selector: 'app-merchant-configuration',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './merchant-configuration.html',
  styleUrl: './merchant-configuration.scss'
})
export class MerchantConfiguration implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);
  private readonly route = inject(ActivatedRoute);

  readonly canEdit = this.auth.hasPermission('merchants.edit') || this.auth.hasPermission('system_settings.edit');
  readonly canApprove = this.auth.hasPermission('merchants.approve') || this.auth.hasPermission('admin.approval.read');

  // Merchants catalog
  readonly merchants = signal<MerchantRef[]>([]);
  readonly selectedMerchantId = signal<string>('');
  readonly merchantSearch = signal<string>('');
  readonly merchantsLoading = signal(false);
  readonly merchantPickerOpen = signal(false);

  // Platform Options & Catalogs
  readonly options = signal<PlatformConfigurationOptionsDto | null>(null);

  // Category A: Merchant Settings State
  readonly currentSettings = signal<MerchantSettingsDto | null>(null);
  readonly versions = signal<MerchantSettingsDto[]>([]);
  readonly settingsLoading = signal(false);
  readonly settingsSaving = signal(false);
  readonly settingsError = signal<string | null>(null);

  // Form State
  formMaxPerTxn = signal<number>(50000);
  formDailyLimit = signal<number>(250000);
  formCurrencies = signal<string[]>(['ETB']);
  formPaymentMethods = signal<string[]>(['telebirr', 'cbebirr']);
  formFeePlanCode = signal<string>('standard_merchant');
  formEffectiveDate = signal<string>('');
  formReason = signal<string>('');

  // Category B: Document Types State
  readonly docTypes = signal<DocumentTypeDto[]>([]);
  readonly merchantRequirements = signal<MerchantDocumentRequirementDto[]>([]);
  readonly docTypesLoading = signal(false);
  readonly docTypeModuleFilter = signal<string>('');
  readonly docTypeStatusFilter = signal<'all' | 'active' | 'inactive'>('all');

  // Document Type Modal
  readonly allowedExtensionOptions = ALLOWED_EXTENSION_OPTIONS;
  readonly extensionOptions = ALLOWED_EXTENSION_OPTIONS;
  readonly docModalOpen = signal(false);
  readonly editingDocType = signal<DocumentTypeDto | null>(null);
  readonly docForm = signal<DocumentTypeForm>({ ...emptyDocTypeForm });
  readonly docModalBusy = signal(false);
  readonly docModalError = signal<string | null>(null);
  readonly docFormErrors = signal<DocumentTypeFormErrors>({});
  readonly extDropdownOpen = signal(false);

  readonly selectedExtensionsLabel = computed(() => {
    const exts = this.docForm().allowedExtensions || [];
    if (exts.length === 0) return 'Select file extensions...';
    const matched = this.allowedExtensionOptions
      .filter(o => exts.includes(o.extension))
      .map(o => o.label);
    return matched.length > 0 ? matched.join(', ') : exts.join(', ');
  });

  toggleExtDropdown(event?: Event): void {
    event?.stopPropagation();
    this.extDropdownOpen.update(v => !v);
  }

  closeExtDropdown(event?: Event): void {
    event?.stopPropagation();
    this.extDropdownOpen.set(false);
  }

  toggleDocExtension(ext: string): void {
    this.docForm.update(form => {
      const current = Array.isArray(form.allowedExtensions) ? form.allowedExtensions : [];
      const exists = current.includes(ext);
      const updated = exists ? current.filter(e => e !== ext) : [...current, ext];
      return { ...form, allowedExtensions: updated };
    });
    this.clearDocError('allowedExtensions');
  }

  isDocExtensionSelected(ext: string): boolean {
    return this.docForm().allowedExtensions?.includes(ext) ?? false;
  }

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent): void {
    const target = event.target as HTMLElement;
    if (this.extDropdownOpen() && !target.closest('.ext-multiselect-dropdown')) {
      this.extDropdownOpen.set(false);
    }
    if (this.merchantPickerOpen() && !target.closest('.merchant-picker')) {
      this.merchantPickerOpen.set(false);
    }
  }

  // Approval Modal
  readonly approveModalOpen = signal(false);
  readonly historyModalOpen = signal(false);
  readonly approvingVersion = signal<MerchantSettingsDto | null>(null);
  readonly approveReason = signal('');
  readonly approveBusy = signal(false);

  readonly selectedMerchant = computed(() => {
    const id = this.selectedMerchantId();
    return this.merchants().find(m => m.id === id) ?? null;
  });

  readonly etbCurrencyOptions = computed(() =>
    this.options()?.currencies.filter(currency => currency.code.toUpperCase() === 'ETB') ?? []
  );

  readonly isLimitIncrease = computed(() => {
    const current = this.currentSettings();
    if (!current) return false;
    return this.formMaxPerTxn() > current.maxPerTransaction || this.formDailyLimit() > current.dailyLimit;
  });

  readonly filteredMerchants = computed(() => {
    const q = this.merchantSearch().toLowerCase().trim();
    if (!q) return this.merchants();
    return this.merchants().filter(m =>
      m.name.toLowerCase().includes(q) ||
      (m.tradingName && m.tradingName.toLowerCase().includes(q)) ||
      m.id.toLowerCase().includes(q)
    );
  });

  toggleMerchantPicker(): void {
    this.merchantSearch.set('');
    this.merchantPickerOpen.update(isOpen => !isOpen);
  }

  readonly filteredDocTypes = computed(() => {
    let rows = this.docTypes();
    const mod = this.docTypeModuleFilter();
    if (mod) {
      rows = rows.filter(t => t.module === mod);
    }
    const stat = this.docTypeStatusFilter();
    if (stat === 'active') {
      rows = rows.filter(t => t.isActive);
    } else if (stat === 'inactive') {
      rows = rows.filter(t => !t.isActive);
    }
    return rows;
  });

  ngOnInit(): void {
    const params = this.route.snapshot.queryParamMap;
    const mId = params.get('merchantId');

    this.loadPlatformOptions();
    this.loadMerchants(mId);
  }

  loadPlatformOptions(): void {
    this.api.get<PlatformConfigurationOptionsDto>('admin/configuration/options').subscribe({
      next: res => {
        if (res.data) {
          this.options.set(res.data);
        }
      },
      error: () => {
        // Fallback options
        this.options.set({
          currencies: [
            { code: 'ETB', name: 'Ethiopian Birr', symbol: 'Br', decimals: 2, isDefault: true },
            { code: 'USD', name: 'US Dollar', symbol: '$', decimals: 2, isDefault: false },
            { code: 'EUR', name: 'Euro', symbol: '€', decimals: 2, isDefault: false },
            { code: 'GBP', name: 'British Pound', symbol: '£', decimals: 2, isDefault: false }
          ],
          paymentMethods: [
            { code: 'telebirr', name: 'Telebirr Mobile Money', providerType: 'wallet', isActive: true },
            { code: 'cbebirr', name: 'CBE Birr', providerType: 'wallet', isActive: true },
            { code: 'mpesa', name: 'M-PESA', providerType: 'wallet', isActive: true },
            { code: 'card', name: 'Card Payments (Visa/MC)', providerType: 'card', isActive: true }
          ],
          feePlans: [
            { code: 'standard_merchant', name: 'Standard Merchant', description: '1.5% blended rate (1 ETB min / 50 ETB cap)', feeType: 'blended', defaultPercentageBps: 150, fixedAmountEtb: 0 },
            { code: 'high_volume_merchant', name: 'High Volume Merchant', description: '1.2% blended rate for high velocity', feeType: 'blended', defaultPercentageBps: 120, fixedAmountEtb: 0 },
            { code: 'flat_rate', name: 'Flat Rate Plan', description: 'Fixed 5.00 ETB per transaction', feeType: 'fixed', defaultPercentageBps: 0, fixedAmountEtb: 5 },
            { code: 'enterprise_tiered', name: 'Enterprise Tiered Plan', description: 'Volume tiered 1.0% - 1.4%', feeType: 'tiered', defaultPercentageBps: 100, fixedAmountEtb: 0 }
          ],
          policyLimits: {
            maxPerTransactionEtb: 5000000,
            maxDailyLimitEtb: 50000000,
            minTransactionEtb: 1,
            requireDualApprovalForLimitIncreases: true
          }
        });
      }
    });
  }

  loadMerchants(preferredId?: string | null): void {
    this.merchantsLoading.set(true);
    this.api.get<PagedResult<AdminMerchantListItemDto>>('admin/merchants', { pageSize: 50 }).subscribe({
      next: res => {
        let items: MerchantRef[] = [];
        if (res.data?.items && res.data.items.length > 0) {
          items = res.data.items.map(m => ({
            id: m.id,
            name: m.legalName || m.name,
            tradingName: m.tradingName,
            status: m.status,
            riskTier: m.riskTier
          }));
        } else {
          // Default known seed merchants
          items = [
            { id: '11111111-1111-1111-1111-111111111111', name: 'Nile Hotel PLC', tradingName: 'Nile Hotel', status: 'Active', riskTier: 'Low' },
            { id: '22222222-2222-2222-2222-222222222222', name: 'Addis Cafe', tradingName: 'Addis Cafe', status: 'UnderReview', riskTier: 'Standard' },
            { id: '33333333-3333-3333-3333-333333333333', name: 'Merkato Electronics', tradingName: 'Merkato Tech', status: 'Active', riskTier: 'Elevated' }
          ];
        }

        this.merchants.set(items);
        this.merchantsLoading.set(false);

        const initial = preferredId && items.some(m => m.id === preferredId)
          ? preferredId
          : items[0]?.id;

        if (initial) {
          this.selectMerchant(initial);
        }
      },
      error: () => {
        const fallback = [
          { id: '11111111-1111-1111-1111-111111111111', name: 'Nile Hotel PLC', tradingName: 'Nile Hotel', status: 'Active', riskTier: 'Low' },
          { id: '22222222-2222-2222-2222-222222222222', name: 'Addis Cafe', tradingName: 'Addis Cafe', status: 'UnderReview', riskTier: 'Standard' },
          { id: '33333333-3333-3333-3333-333333333333', name: 'Merkato Electronics', tradingName: 'Merkato Tech', status: 'Active', riskTier: 'Elevated' }
        ];
        this.merchants.set(fallback);
        this.merchantsLoading.set(false);
        this.selectMerchant(fallback[0].id);
      }
    });
  }

  selectMerchant(id: string): void {
    if (!id) return;
    this.selectedMerchantId.set(id);
    this.merchantPickerOpen.set(false);
    this.merchantSearch.set('');
    this.loadMerchantSettings(id);
  }

  loadMerchantSettings(merchantId: string): void {
    this.settingsLoading.set(true);
    this.settingsError.set(null);

    // Fetch active settings and versions
    this.api.get<MerchantSettingsDto>(`merchants/${merchantId}/settings`).subscribe({
      next: res => {
        const active = res.data ?? null;
        this.currentSettings.set(active);
        if (active) {
          this.formMaxPerTxn.set(active.maxPerTransaction);
          this.formDailyLimit.set(active.dailyLimit);
          this.formCurrencies.set(['ETB']);
          this.formPaymentMethods.set([...active.enabledPaymentMethods]);
          this.formFeePlanCode.set(active.feePlanCode);
        } else {
          // Defaults for new merchant
          this.formMaxPerTxn.set(50000);
          this.formDailyLimit.set(250000);
          this.formCurrencies.set(['ETB']);
          this.formPaymentMethods.set(['telebirr', 'cbebirr']);
          this.formFeePlanCode.set('standard_merchant');
        }
        this.settingsLoading.set(false);
      },
      error: err => {
        this.settingsError.set(ApiService.errorMessage(err));
        this.settingsLoading.set(false);
      }
    });

    this.api.get<MerchantSettingsDto[]>(`merchants/${merchantId}/settings/versions`).subscribe({
      next: res => {
        this.versions.set(res.data ?? []);
      },
      error: () => {
        this.versions.set([]);
      }
    });
  }

  loadMerchantDocumentRequirements(merchantId: string): void {
    this.api.get<MerchantDocumentRequirementDto[]>(`admin/merchants/${merchantId}/document-requirements`).subscribe({
      next: res => {
        this.merchantRequirements.set(res.data ?? []);
      },
      error: () => {
        this.merchantRequirements.set([]);
      }
    });
  }

  toggleCurrency(code: string): void {
    const list = new Set(this.formCurrencies());
    if (list.has(code)) {
      if (list.size > 1) list.delete(code);
      else this.toast.error('At least one currency must remain selected.');
    } else {
      list.add(code);
    }
    this.formCurrencies.set(Array.from(list));
  }

  togglePaymentMethod(code: string): void {
    const list = new Set(this.formPaymentMethods());
    if (list.has(code)) {
      if (list.size > 1) list.delete(code);
      else this.toast.error('At least one payment method must remain selected.');
    } else {
      list.add(code);
    }
    this.formPaymentMethods.set(Array.from(list));
  }

  submitSettings(): void {
    const merchantId = this.selectedMerchantId();
    if (!merchantId || this.settingsSaving() || !this.canEdit) return;

    const maxTxn = Number(this.formMaxPerTxn());
    const daily = Number(this.formDailyLimit());

    if (!Number.isFinite(maxTxn) || maxTxn <= 0) {
      this.toast.error('Per-transaction maximum must be greater than 0.');
      return;
    }
    if (!Number.isFinite(daily) || daily < maxTxn) {
      this.toast.error('Daily limit cannot be less than per-transaction maximum.');
      return;
    }

    const limits = this.options()?.policyLimits;
    if (limits && maxTxn > limits.maxPerTransactionEtb) {
      this.toast.error(`Per-transaction maximum cannot exceed platform ceiling of ${limits.maxPerTransactionEtb.toLocaleString()} ETB.`);
      return;
    }
    if (limits && daily > limits.maxDailyLimitEtb) {
      this.toast.error(`Daily limit cannot exceed platform ceiling of ${limits.maxDailyLimitEtb.toLocaleString()} ETB.`);
      return;
    }

    const payload: SubmitMerchantSettingsRequest = {
      maxPerTransaction: maxTxn,
      dailyLimit: daily,
      allowedCurrencies: this.formCurrencies(),
      enabledPaymentMethods: this.formPaymentMethods(),
      feePlanCode: this.formFeePlanCode(),
      effectiveFromUtc: this.formEffectiveDate() ? new Date(this.formEffectiveDate()).toISOString() : undefined,
      reason: this.formReason().trim() || undefined
    };

    this.settingsSaving.set(true);
    this.api.put<MerchantSettingsDto>(`merchants/${merchantId}/settings`, payload).subscribe({
      next: res => {
        this.settingsSaving.set(false);
        const saved = res.data;
        if (saved?.status === 'pending_approval') {
          this.toast.success('Limit increase submitted for Dual Approval. Awaiting reviewer sign-off.');
        } else {
          this.toast.success('Merchant configuration saved successfully.');
        }
        this.formReason.set('');
        this.loadMerchantSettings(merchantId);
      },
      error: err => {
        this.settingsSaving.set(false);
        this.toast.error(ApiService.errorMessage(err));
      }
    });
  }

  openApproveModal(v: MerchantSettingsDto): void {
    this.approvingVersion.set(v);
    this.approveReason.set('');
    this.approveModalOpen.set(true);
  }

  closeApproveModal(): void {
    if (this.approveBusy()) return;
    this.approveModalOpen.set(false);
    this.approvingVersion.set(null);
  }

  confirmApproval(): void {
    const v = this.approvingVersion();
    const mId = this.selectedMerchantId();
    if (!v || !mId || this.approveBusy()) return;

    this.approveBusy.set(true);
    this.api.post<MerchantSettingsDto>(`admin/merchants/${mId}/settings/${v.id}/approve`, {
      reason: this.approveReason().trim() || 'Approved by administrator'
    }).subscribe({
      next: () => {
        this.approveBusy.set(false);
        this.closeApproveModal();
        this.toast.success(`Version ${v.version} approved and activated.`);
        this.loadMerchantSettings(mId);
      },
      error: err => {
        this.approveBusy.set(false);
        this.toast.error(ApiService.errorMessage(err));
      }
    });
  }

  // ── Category B: Document Types Methods ─────────────────────────────────

  loadDocumentTypes(): void {
    this.docTypesLoading.set(true);
    this.api.get<DocumentTypeDto[]>('document-types', {
      module: this.docTypeModuleFilter() || undefined,
      activeOnly: this.docTypeStatusFilter() === 'active' ? true : undefined
    }).subscribe({
      next: res => {
        this.docTypes.set(res.data ?? []);
        this.docTypesLoading.set(false);
      },
      error: err => {
        this.toast.error(ApiService.errorMessage(err));
        this.docTypesLoading.set(false);
      }
    });
  }

  openCreateDocType(): void {
    this.editingDocType.set(null);
    this.docForm.set({ ...emptyDocTypeForm });
    this.docFormErrors.set({});
    this.docModalError.set(null);
    this.extDropdownOpen.set(false);
    this.docModalOpen.set(true);
  }

  openEditDocType(row: DocumentTypeDto): void {
    this.editingDocType.set(row);
    const rowExts = (row.allowedExtensions || [])
      .map(e => {
        const clean = e.trim().toLowerCase().replace(/^\./, '');
        return clean === 'jpeg' ? 'jpg' : clean;
      })
      .filter(e => ['pdf', 'csv', 'jpg', 'png'].includes(e));

    this.docForm.set({
      name: row.name,
      module: row.module,
      documentCategory: row.documentCategory,
      allowedExtensions: rowExts.length > 0 ? Array.from(new Set(rowExts)) : ['pdf'],
      maxFileSizeMb: (row.maxFileSizeBytes / (1024 * 1024)).toString(),
      description: row.description ?? '',
      isActive: row.isActive,
      isRequired: row.isRequired ?? true
    });
    this.docFormErrors.set({});
    this.docModalError.set(null);
    this.extDropdownOpen.set(false);
    this.docModalOpen.set(true);
  }

  closeDocModal(): void {
    if (this.docModalBusy()) return;
    this.extDropdownOpen.set(false);
    this.docModalOpen.set(false);
  }

  clearDocError(field: keyof DocumentTypeFormErrors): void {
    const current = this.docFormErrors();
    if (current[field]) {
      const updated = { ...current };
      delete updated[field];
      this.docFormErrors.set(updated);
    }
    if (this.docModalError()) {
      this.docModalError.set(null);
    }
  }

  validateDocForm(): boolean {
    const form = this.docForm();
    const errors: DocumentTypeFormErrors = {};

    // Name validation
    const name = form.name?.trim() || '';
    if (!name) {
      errors.name = 'Name is required';
    } else if (name.length > 150) {
      errors.name = 'Name cannot exceed 150 characters';
    }

    // Module validation
    const mod = form.module?.trim() || '';
    if (!mod) {
      errors.module = 'Module is required';
    } else if (!['merchant', 'shared', 'identity', 'payment', 'admin'].includes(mod.toLowerCase())) {
      errors.module = 'Please select a valid module';
    }

    // Document Category validation
    if (!form.documentCategory) {
      errors.documentCategory = 'Document category is required';
    }

    // Max File Size validation
    const mbStr = form.maxFileSizeMb != null ? String(form.maxFileSizeMb).trim() : '';
    if (!mbStr) {
      errors.maxFileSizeMb = 'Max file size is required';
    } else {
      const mb = Number(mbStr);
      if (!Number.isFinite(mb) || mb <= 0) {
        errors.maxFileSizeMb = 'Max file size must be greater than 0 MB';
      } else if (mb > 500) {
        errors.maxFileSizeMb = 'Max file size cannot exceed 500 MB';
      }
    }

    // Allowed Extensions validation
    const exts = Array.isArray(form.allowedExtensions) ? form.allowedExtensions : [];
    if (exts.length === 0) {
      errors.allowedExtensions = 'At least one file extension is required';
    }

    // Description validation (optional)
    if (form.description && form.description.length > 500) {
      errors.description = 'Description cannot exceed 500 characters';
    }

    this.docFormErrors.set(errors);
    return Object.keys(errors).length === 0;
  }

  submitDocModal(): void {
    if (this.docModalBusy()) return;

    if (!this.validateDocForm()) {
      return;
    }

    const form = this.docForm();
    const mb = Number(form.maxFileSizeMb);
    const exts = Array.isArray(form.allowedExtensions) ? form.allowedExtensions : [];

    const body = {
      name: form.name.trim(),
      module: form.module.trim().toLowerCase(),
      documentCategory: form.documentCategory,
      allowedExtensions: exts,
      allowedMimeTypes: inferMimeTypesFromExtensions(exts),
      maxFileSizeBytes: Math.round(mb * 1024 * 1024),
      description: form.description.trim() || null,
      isActive: form.isActive,
      isRequired: form.isRequired
    };

    this.docModalBusy.set(true);
    this.docModalError.set(null);

    const editing = this.editingDocType();
    const request = editing
      ? this.api.put<DocumentTypeDto>(`document-types/${editing.id}`, body)
      : this.api.post<DocumentTypeDto>('document-types', body);

    request.subscribe({
      next: () => {
        this.docModalBusy.set(false);
        this.docModalOpen.set(false);
        this.toast.success(editing ? 'Document type updated.' : 'Document type created.');
        this.loadDocumentTypes();
        if (this.selectedMerchantId()) {
          this.loadMerchantDocumentRequirements(this.selectedMerchantId());
        }
      },
      error: err => {
        this.docModalBusy.set(false);
        this.handleDocBackendErrors(err);
      }
    });
  }

  private handleDocBackendErrors(err: unknown): void {
    const currentErrors: DocumentTypeFormErrors = { ...this.docFormErrors() };
    let unmappedMessage: string | null = null;

    if (err instanceof HttpErrorResponse) {
      const errorBody = err.error;

      // Check for ValidationProblemDetails `errors` dict: { "Name": ["..."], "Module": ["..."] }
      if (errorBody && typeof errorBody === 'object' && errorBody.errors) {
        const errMap = errorBody.errors as Record<string, string[]>;
        let hasMapped = false;
        for (const [key, msgs] of Object.entries(errMap)) {
          const msg = Array.isArray(msgs) ? msgs[0] : String(msgs);
          const lowerKey = key.toLowerCase();
          if (lowerKey.includes('name')) {
            currentErrors.name = msg;
            hasMapped = true;
          } else if (lowerKey.includes('module')) {
            currentErrors.module = msg;
            hasMapped = true;
          } else if (lowerKey.includes('category')) {
            currentErrors.documentCategory = msg;
            hasMapped = true;
          } else if (lowerKey.includes('size') || lowerKey.includes('bytes')) {
            currentErrors.maxFileSizeMb = msg;
            hasMapped = true;
          } else if (lowerKey.includes('extension') || lowerKey.includes('mime')) {
            currentErrors.allowedExtensions = msg;
            hasMapped = true;
          } else if (lowerKey.includes('desc')) {
            currentErrors.description = msg;
            hasMapped = true;
          }
        }
        if (!hasMapped) {
          unmappedMessage = errorBody.detail || errorBody.message || errorBody.title || ApiService.errorMessage(err);
        }
      } else if (errorBody && typeof errorBody === 'object') {
        const code = (errorBody.code || '').toLowerCase();
        const message = errorBody.message || errorBody.detail || '';

        if (code === 'document_type.name_exists' || code.includes('name_exists') || err.status === 409) {
          currentErrors.name = message || 'A document type with this name already exists.';
        } else if (code === 'document_type.category_required' || code === 'document_type.invalid_category') {
          currentErrors.documentCategory = message || 'Please select a valid document category.';
        } else if (code === 'document_type.name_required' || code.includes('name_required')) {
          currentErrors.name = message || 'Name is required.';
        } else if (code === 'document_type.invalid_name') {
          currentErrors.name = message || 'Name cannot exceed 150 characters.';
        } else if (code === 'document_type.module_required' || code === 'document_type.invalid_module' || code.includes('module')) {
          currentErrors.module = message || 'Please select a valid module.';
        } else if (code === 'document_type.invalid_max_file_size' || code.includes('file_size') || code.includes('max_size')) {
          currentErrors.maxFileSizeMb = message || 'Max file size must be greater than 0 MB.';
        } else if (code === 'document_type.invalid_allowed_extensions' || code.includes('extension')) {
          currentErrors.allowedExtensions = message || 'At least one file extension is required.';
        } else {
          unmappedMessage = message || errorBody.title || ApiService.errorMessage(err);
        }
      } else {
        unmappedMessage = ApiService.errorMessage(err);
      }
    } else {
      unmappedMessage = 'An unexpected error occurred while saving the document type.';
    }

    this.docFormErrors.set(currentErrors);
    if (unmappedMessage) {
      this.docModalError.set(unmappedMessage);
    }
  }

  deactivateDocType(row: DocumentTypeDto): void {
    if (!this.canEdit || !row.isActive) return;

    Swal.fire({
      title: 'Deactivate Document Type?',
      text: `Are you sure you want to deactivate "${row.name}"? Existing historical documents will be preserved, but new uploads will be blocked.`,
      icon: 'warning',
      showCancelButton: true,
      confirmButtonText: 'Yes, deactivate',
      cancelButtonText: 'Cancel',
      confirmButtonColor: '#c93b2b',
      cancelButtonColor: '#61737F',
      reverseButtons: true,
      focusCancel: true,
      customClass: {
        popup: 'xpay-swal-popup'
      }
    }).then(result => {
      if (result.isConfirmed) {
        this.api.post<DocumentTypeDto>(`document-types/${row.id}/deactivate`, {}).subscribe({
          next: () => {
            this.toast.success(`Document type "${row.name}" deactivated.`);
            this.loadDocumentTypes();
            if (this.selectedMerchantId()) {
              this.loadMerchantDocumentRequirements(this.selectedMerchantId());
            }
          },
          error: err => {
            this.toast.error(ApiService.errorMessage(err));
          }
        });
      }
    });
  }

  fmtSize(bytes: number): string {
    if (bytes >= 1024 * 1024) {
      const mb = bytes / (1024 * 1024);
      return `${mb % 1 === 0 ? mb.toFixed(0) : mb.toFixed(1)} MB`;
    }
    if (bytes >= 1024) return `${Math.round(bytes / 1024)} KB`;
    return `${bytes} B`;
  }

  fmtDate(v: string | null | undefined): string {
    if (!v) return '—';
    return new Date(v).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' });
  }

  fmtDateTime(v: string | null | undefined): string {
    if (!v) return '—';
    return new Date(v).toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' });
  }
}
