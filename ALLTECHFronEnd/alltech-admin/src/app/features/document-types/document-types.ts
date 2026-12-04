import { Component, OnInit, inject, signal, computed, HostListener } from '@angular/core';

import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import Swal from 'sweetalert2';
import { DocumentCategoryOptionDto, DocumentTypeDto } from '../../shared/models/admin';
import { ALLOWED_EXTENSION_OPTIONS, inferMimeTypesFromExtensions } from '../merchant-configuration/merchant-configuration';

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

const emptyForm: DocumentTypeForm = {
  name: '',
  module: 'merchant',
  documentCategory: '',
  allowedExtensions: ['pdf'],
  maxFileSizeMb: '10',
  description: '',
  isActive: true,
  isRequired: true
};

@Component({
  selector: 'app-document-types',
  standalone: true,
  imports: [],
  templateUrl: './document-types.html',
  styleUrl: './document-types.scss'
})
export class DocumentTypes implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);

  readonly canEdit = this.auth.hasPermission('system_settings.edit');

  readonly modules = ['merchant', 'identity', 'payment', 'admin', 'shared'] as const;

  readonly categories = signal<DocumentCategoryOptionDto[]>([]);
  readonly types = signal<DocumentTypeDto[]>([]);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly moduleFilter = signal('');
  readonly categoryFilter = signal('');
  readonly activeFilter = signal<'all' | 'active' | 'inactive'>('all');

  readonly allowedExtensionOptions = ALLOWED_EXTENSION_OPTIONS;
  readonly modalOpen = signal(false);
  readonly editing = signal<DocumentTypeDto | null>(null);
  readonly form = signal<DocumentTypeForm>({ ...emptyForm });
  readonly modalBusy = signal(false);
  readonly modalError = signal<string | null>(null);
  readonly extDropdownOpen = signal(false);

  readonly selectedExtensionsLabel = computed(() => {
    const exts = this.form().allowedExtensions || [];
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

  toggleExtension(ext: string): void {
    this.form.update(f => {
      const current = Array.isArray(f.allowedExtensions) ? f.allowedExtensions : [];
      const exists = current.includes(ext);
      const updated = exists ? current.filter(e => e !== ext) : [...current, ext];
      return { ...f, allowedExtensions: updated };
    });
  }

  isExtensionSelected(ext: string): boolean {
    return this.form().allowedExtensions?.includes(ext) ?? false;
  }

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent): void {
    if (!this.extDropdownOpen()) return;
    const target = event.target as HTMLElement;
    if (!target.closest('.ext-multiselect-dropdown')) {
      this.extDropdownOpen.set(false);
    }
  }

  ngOnInit(): void {
    this.loadCategories();
    this.load();
  }

  loadCategories(): void {
    this.api.get<DocumentCategoryOptionDto[]>('document-types/categories').subscribe({
      next: r => this.categories.set(r.data ?? []),
      error: e => this.toast.error(ApiService.errorMessage(e))
    });
  }

  categoryLabel(value: string): string {
    return this.categories().find(c => c.value === value)?.label ?? value;
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    const module = this.moduleFilter();
    this.api.get<DocumentTypeDto[]>('document-types', {
      module: module || undefined,
      category: this.categoryFilter() || undefined,
      activeOnly: this.activeFilter() === 'active' ? true : undefined
    }).subscribe({
      next: r => {
        let rows = r.data ?? [];
        if (this.activeFilter() === 'inactive') {
          rows = rows.filter(t => !t.isActive);
        }
        this.types.set(rows);
        this.loading.set(false);
      },
      error: e => {
        this.error.set(ApiService.errorMessage(e));
        this.loading.set(false);
      }
    });
  }

  openCreate(): void {
    this.editing.set(null);
    this.form.set({ ...emptyForm });
    this.modalError.set(null);
    this.extDropdownOpen.set(false);
    this.modalOpen.set(true);
  }

  openEdit(row: DocumentTypeDto): void {
    this.editing.set(row);
    const rowExts = (row.allowedExtensions || [])
      .map(e => {
        const clean = e.trim().toLowerCase().replace(/^\./, '');
        return clean === 'jpeg' ? 'jpg' : clean;
      })
      .filter(e => ['pdf', 'csv', 'jpg', 'png'].includes(e));

    this.form.set({
      name: row.name,
      module: row.module,
      documentCategory: row.documentCategory,
      allowedExtensions: rowExts.length > 0 ? Array.from(new Set(rowExts)) : ['pdf'],
      maxFileSizeMb: (row.maxFileSizeBytes / (1024 * 1024)).toString(),
      description: row.description ?? '',
      isActive: row.isActive,
      isRequired: row.isRequired ?? true
    });
    this.modalError.set(null);
    this.extDropdownOpen.set(false);
    this.modalOpen.set(true);
  }

  deactivate(row: DocumentTypeDto): void {
    if (!this.canEdit || !row.isActive) return;

    Swal.fire({
      title: 'Deactivate Document Type?',
      text: `Are you sure you want to deactivate "${row.name}"? Historical documents will be preserved, but new uploads of this type will be disallowed.`,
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
            this.load();
          },
          error: e => {
            this.toast.error(ApiService.errorMessage(e));
          }
        });
      }
    });
  }

  closeModal(): void {
    if (this.modalBusy()) return;
    this.extDropdownOpen.set(false);
    this.modalOpen.set(false);
  }

  setField<K extends keyof DocumentTypeForm>(key: K, value: DocumentTypeForm[K]): void {
    this.form.update(f => ({ ...f, [key]: value }));
  }

  valueOf(event: Event): string {
    return (event.target as HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement).value;
  }

  checkedOf(event: Event): boolean {
    return (event.target as HTMLInputElement).checked;
  }

  submitModal(): void {
    if (!this.canEdit || this.modalBusy()) return;
    const form = this.form();
    const mb = Number(form.maxFileSizeMb);
    if (!Number.isFinite(mb) || mb <= 0) {
      this.modalError.set('Max file size must be greater than 0 MB.');
      return;
    }

    if (!form.documentCategory) {
      this.modalError.set('Document category is required.');
      return;
    }

    const exts = Array.isArray(form.allowedExtensions) ? form.allowedExtensions : [];
    if (exts.length === 0) {
      this.modalError.set('At least one file extension must be selected.');
      return;
    }

    const body = {
      name: form.name.trim(),
      module: form.module,
      documentCategory: form.documentCategory,
      allowedExtensions: exts,
      allowedMimeTypes: inferMimeTypesFromExtensions(exts),
      maxFileSizeBytes: Math.round(mb * 1024 * 1024),
      description: form.description.trim() || null,
      isActive: form.isActive,
      isRequired: form.isRequired
    };

    this.modalBusy.set(true);
    this.modalError.set(null);
    const editing = this.editing();
    const request = editing
      ? this.api.put<DocumentTypeDto>(`document-types/${editing.id}`, body)
      : this.api.post<DocumentTypeDto>('document-types', body);

    request.subscribe({
      next: () => {
        this.modalBusy.set(false);
        this.modalOpen.set(false);
        this.toast.success(editing ? 'Document type updated.' : 'Document type created.');
        this.load();
      },
      error: e => {
        this.modalBusy.set(false);
        this.modalError.set(ApiService.errorMessage(e));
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

  fmtDate(v: string | null): string {
    if (!v) return '—';
    return new Date(v).toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' });
  }
}

function splitList(raw: string): string[] {
  return raw.split(/[,;\s]+/).map(s => s.trim()).filter(Boolean);
}
