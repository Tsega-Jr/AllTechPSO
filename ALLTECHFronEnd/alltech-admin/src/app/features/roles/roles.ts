import { Component, OnInit, inject, signal, computed } from '@angular/core';
import { CommonModule } from '@angular/common';

import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { PermissionCatalog, PermissionModule } from '../../core/services/permission-catalog.service';
import { ToastService } from '../../core/services/toast.service';
import { PermissionDto, RoleDto } from '../../shared/models/identity';

type RoleScope = 'platform' | 'merchant';
type ModuleState = 'all' | 'some' | 'none';

/** Codes on the "prepare" side of a change; paired with `<prefix>.approve` they break separation of duties. */
const REQUEST_SIDE = ['edit', 'create', 'submit', 'propose'];

export interface SodWarning {
  area: string;
  codes: string[];
}

@Component({
  selector: 'app-roles',
  standalone: true,
  imports: [CommonModule],
  templateUrl: './roles.html',
  styleUrl: './roles.scss'
})
export class Roles implements OnInit {
  private readonly api   = inject(ApiService);
  private readonly auth  = inject(AuthService);
  private readonly toast = inject(ToastService);
  readonly catalog       = inject(PermissionCatalog);

  readonly canCreate            = this.auth.hasPermission('roles.create');
  readonly canEdit              = this.auth.hasPermission('roles.edit');
  readonly canDelete            = this.auth.hasPermission('roles.delete');
  readonly canManagePermissions = this.auth.hasPermission('roles.managePermissions');
  readonly canView              = this.auth.hasPermission('roles.view');

  // ── raw data ──────────────────────────────────────────────────────────────
  readonly roles   = signal<RoleDto[]>([]);
  readonly loading = signal(false);
  readonly error   = signal<string | null>(null);

  // ── search / pagination ───────────────────────────────────────────────────
  readonly searchQuery   = signal('');
  readonly pageSize      = signal(10);
  readonly currentPage   = signal(1);
  readonly pageSizeOptions = [5, 10, 25, 50];

  readonly filteredRoles = computed(() => {
    const q = this.searchQuery().toLowerCase().trim();
    if (!q) return this.roles();
    return this.roles().filter(r =>
      r.name.toLowerCase().includes(q) ||
      (r.description ?? '').toLowerCase().includes(q)
    );
  });

  readonly totalPages = computed(() =>
    Math.max(1, Math.ceil(this.filteredRoles().length / this.pageSize()))
  );

  readonly pagedRoles = computed(() => {
    const page  = Math.min(this.currentPage(), this.totalPages());
    const start = (page - 1) * this.pageSize();
    return this.filteredRoles().slice(start, start + this.pageSize());
  });

  /** Visible page numbers (at most 5, with ellipsis logic handled in template). */
  readonly pageNumbers = computed(() => {
    const total = this.totalPages();
    if (total <= 7) return Array.from({ length: total }, (_, i) => i + 1);
    const cur   = this.currentPage();
    const pages: (number | '…')[] = [1];
    if (cur > 3)              pages.push('…');
    for (let p = Math.max(2, cur - 1); p <= Math.min(total - 1, cur + 1); p++) pages.push(p);
    if (cur < total - 2)      pages.push('…');
    pages.push(total);
    return pages;
  });

  readonly rangeStart = computed(() => (this.currentPage() - 1) * this.pageSize() + 1);
  readonly rangeEnd   = computed(() => Math.min(this.currentPage() * this.pageSize(), this.filteredRoles().length));

  // ── modal state ───────────────────────────────────────────────────────────
  readonly modalOpen       = signal(false);
  readonly editingRole     = signal<RoleDto | null>(null);
  readonly formName        = signal('');
  readonly formDescription = signal('');
  readonly selectedPerms   = signal<Set<string>>(new Set());
  readonly modalBusy       = signal(false);
  readonly modalError      = signal<string | null>(null);
  readonly permSearch      = signal('');
  readonly expandedModules = signal<Set<string>>(new Set());
  /** Which side of the catalog the role belongs to; taken from the role, never guessed from its name. */
  readonly modalScope      = signal<RoleScope>('platform');
  readonly showOtherScope  = signal(false);

  readonly catalogReady = computed(() => this.catalog.state() === 'ok');

  private isMerchantModule(module: string): boolean {
    return module.startsWith('merchant_');
  }

  private inScope(module: string): boolean {
    return this.isMerchantModule(module) === (this.modalScope() === 'merchant');
  }

  /** Modules for the role's own scope, plus the other scope when asked, filtered by the search down to single permissions. */
  readonly visibleGroups = computed<PermissionModule[]>(() => {
    const q = this.permSearch().toLowerCase().trim();
    const groups = this.catalog.groups();
    const scoped = q || this.showOtherScope() ? groups : groups.filter(g => this.inScope(g.module));
    if (!q) return scoped;
    return scoped
      .map(g => g.module.toLowerCase().includes(q)
        ? g
        : { module: g.module, permissions: g.permissions.filter(p =>
            p.code.toLowerCase().includes(q) || (p.description ?? '').toLowerCase().includes(q)) })
      .filter(g => g.permissions.length > 0);
  });

  readonly otherScopeModuleCount = computed(() =>
    this.catalog.groups().filter(g => !this.inScope(g.module)).length);

  /** Request-side and approve permissions held together for the same area. Shown, never enforced. */
  readonly sodWarnings = computed<SodWarning[]>(() => {
    const selected = this.selectedPerms();
    const codes = this.catalog.permissions().filter(p => selected.has(p.id)).map(p => p.code);
    const byArea = new Map<string, string[]>();
    for (const code of codes) {
      const dot = code.lastIndexOf('.');
      if (dot <= 0) continue;
      const area = code.slice(0, dot);
      byArea.set(area, [...(byArea.get(area) ?? []), code]);
    }
    const warnings: SodWarning[] = [];
    for (const [area, list] of byArea) {
      const approve = list.find(c => c.endsWith('.approve'));
      const prepare = list.filter(c => REQUEST_SIDE.includes(c.slice(c.lastIndexOf('.') + 1)));
      if (approve && prepare.length) warnings.push({ area, codes: [...prepare, approve] });
    }
    return warnings.sort((a, b) => a.area.localeCompare(b.area));
  });

  // ── delete confirm ────────────────────────────────────────────────────────
  readonly confirmDelete = signal<RoleDto | null>(null);
  readonly deleteBusy    = signal(false);
  readonly actionError   = signal<string | null>(null);

  // ─────────────────────────────────────────────────────────────────────────
  ngOnInit(): void { this.loadRoles(); }

  // ── permission helpers ────────────────────────────────────────────────────
  isApprove(p: PermissionDto): boolean { return p.code.endsWith('.approve'); }

  hasApprove(group: PermissionModule): boolean { return group.permissions.some(p => this.isApprove(p)); }

  isSelected(p: PermissionDto): boolean { return this.selectedPerms().has(p.id); }

  /** All, some or none of the module's permissions (the full module, not just the search hits). */
  moduleState(module: string): ModuleState {
    const perms = this.catalog.groups().find(g => g.module === module)?.permissions ?? [];
    const count = perms.filter(p => this.selectedPerms().has(p.id)).length;
    return count === 0 ? 'none' : count === perms.length ? 'all' : 'some';
  }

  selectedInModule(module: string): number {
    const perms = this.catalog.groups().find(g => g.module === module)?.permissions ?? [];
    return perms.filter(p => this.selectedPerms().has(p.id)).length;
  }

  isExpanded(module: string): boolean {
    return !!this.permSearch().trim() || this.expandedModules().has(module);
  }

  toggleExpanded(module: string): void {
    this.expandedModules.update(set => {
      const next = new Set(set);
      next.has(module) ? next.delete(module) : next.add(module);
      return next;
    });
  }

  /**
   * Ticking a module grants everything in it except `*.approve` codes, which must be ticked one
   * by one so preparing and approving a change do not end up in one role by accident.
   * Unticking removes everything, approvals included.
   */
  toggleModule(module: string, checked: boolean): void {
    if (!this.canManagePermissions) return;
    const perms = this.catalog.groups().find(g => g.module === module)?.permissions ?? [];
    this.selectedPerms.update(current => {
      const next = new Set(current);
      for (const p of perms) {
        if (!checked) next.delete(p.id);
        else if (!this.isApprove(p)) next.add(p.id);
      }
      return next;
    });
  }

  togglePermission(permissionId: string, checked: boolean): void {
    if (!this.canManagePermissions) return;
    this.selectedPerms.update(current => {
      const next = new Set(current);
      checked ? next.add(permissionId) : next.delete(permissionId);
      return next;
    });
  }

  selectAllPerms(): void {
    if (!this.canManagePermissions) return;
    this.selectedPerms.update(current => {
      const next = new Set(current);
      for (const p of this.catalog.permissions()) next.add(p.id);
      return next;
    });
  }

  clearAllPerms(): void {
    if (!this.canManagePermissions) return;
    this.selectedPerms.set(new Set());
  }

  valueOf(event: Event):   string  { return (event.target as HTMLInputElement | HTMLSelectElement).value; }
  checkedOf(event: Event): boolean { return (event.target as HTMLInputElement).checked; }

  // ── search / pagination actions ───────────────────────────────────────────
  onSearch(q: string): void {
    this.searchQuery.set(q);
    this.currentPage.set(1);
  }

  onPageSizeChange(size: string): void {
    this.pageSize.set(Number(size));
    this.currentPage.set(1);
  }

  goToPage(p: number | '…'): void {
    if (p === '…') return;
    this.currentPage.set(Math.min(Math.max(1, p), this.totalPages()));
  }

  prevPage(): void { if (this.currentPage() > 1) this.currentPage.update(p => p - 1); }
  nextPage(): void { if (this.currentPage() < this.totalPages()) this.currentPage.update(p => p + 1); }

  // ── data ──────────────────────────────────────────────────────────────────
  loadRoles(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.get<RoleDto[]>('roles').subscribe({
      next:  res => { this.roles.set(res.data ?? []); this.loading.set(false); },
      error: err => { this.error.set(ApiService.errorMessage(err)); this.loading.set(false); }
    });
    this.catalog.load();
  }

  // ── modal actions ─────────────────────────────────────────────────────────
  private resetModal(role: RoleDto | null): void {
    this.editingRole.set(role);
    this.formName.set(role?.name ?? '');
    this.formDescription.set(role?.description ?? '');
    this.selectedPerms.set(new Set(role?.permissionIds ?? []));
    this.permSearch.set('');
    this.expandedModules.set(new Set());
    this.modalScope.set(role?.scope === 'merchant' ? 'merchant' : 'platform');
    this.showOtherScope.set(false);
    this.modalError.set(null);
    this.modalBusy.set(false);
    this.modalOpen.set(true);
    if (this.catalog.state() === 'error') this.catalog.retry();
  }

  openCreate(): void { this.resetModal(null); }

  openEdit(role: RoleDto): void { this.resetModal(role); }

  closeModal(): void { if (this.modalBusy()) return; this.modalOpen.set(false); }

  saveModal(): void {
    const editing = this.editingRole();
    if (this.modalBusy()) return;
    if (!this.formName().trim()) {
      this.modalError.set('A role name is required.');
      this.toast.error('A role name is required.');
      return;
    }
    // Without the catalog the dialog cannot show what is granted, so a save could silently drop permissions.
    if (!this.catalogReady()) {
      this.modalError.set('The permission list has not loaded, so the role cannot be saved safely.');
      return;
    }
    this.modalBusy.set(true);
    this.modalError.set(null);
    const permissionIds = [...this.selectedPerms()];
    const body    = { name: this.formName().trim(), description: this.formDescription().trim() || null, permissionIds };
    const request = editing
      ? this.api.put<RoleDto>(`roles/${editing.id}`, body)
      : this.api.post<RoleDto>('roles', body);
    request.subscribe({
      next:  () => {
        this.modalBusy.set(false);
        this.modalOpen.set(false);
        this.toast.success(editing ? 'Role updated successfully.' : 'Role created successfully.');
        this.loadRoles();
      },
      error: err => {
        this.modalBusy.set(false);
        this.modalError.set(null);
        this.toast.error(ApiService.errorMessage(err), 'Cannot Save Role');
      }
    });
  }

  // ── delete actions ────────────────────────────────────────────────────────
  requestDelete(role: RoleDto): void { this.confirmDelete.set(role); }
  cancelDelete():               void { this.confirmDelete.set(null); }

  confirmDeleteRole(): void {
    const role = this.confirmDelete();
    if (!role || this.deleteBusy()) return;
    this.deleteBusy.set(true);
    this.actionError.set(null);
    this.api.delete(`roles/${role.id}`).subscribe({
      next:  () => {
        this.deleteBusy.set(false);
        this.confirmDelete.set(null);
        this.toast.success('Role deleted successfully.');
        this.loadRoles();
      },
      error: err => {
        this.deleteBusy.set(false);
        this.confirmDelete.set(null);
        this.actionError.set(null);
        this.toast.error(ApiService.errorMessage(err), 'Cannot Delete Role');
      }
    });
  }
}
