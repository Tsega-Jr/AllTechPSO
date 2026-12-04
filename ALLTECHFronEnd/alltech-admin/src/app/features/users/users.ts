import { Component, OnInit, inject, signal, computed } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { catchError, of } from 'rxjs';

import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { PagedResult, RoleDto, User, UserDetail, UserStatus, UserType } from '../../shared/models/identity';

interface UserForm {
  fullName: string;
  phone: string;
  email: string;
  type: UserType;
  status: UserStatus;
  password: string;
  roleIds: string[];
}

const emptyForm: UserForm = { fullName: '', phone: '', email: '', type: 'Staff', status: 'Active', password: '', roleIds: [] };

@Component({
  selector: 'app-users',
  standalone: true,
  imports: [],
  templateUrl: './users.html',
  styleUrl: './users.scss'
})
export class Users implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);
  readonly isMerchantUsers = inject(ActivatedRoute).snapshot.data['userType'] === 'Merchant';

  readonly canCreate = this.auth.hasPermission('users.create');
  readonly canEdit = this.auth.hasPermission('users.edit');
  readonly canDelete = this.auth.hasPermission('users.delete');
  readonly canManageRoles = this.auth.hasPermission('users.manageRoles');
  readonly canReset = this.auth.hasPermission('users.resetPassword');
  readonly canView = this.auth.hasPermission('users.view');

  readonly createTypes: UserType[] = this.isMerchantUsers ? ['Merchant'] : ['Staff', 'Developer'];
  readonly types: UserType[] = this.isMerchantUsers
    ? ['Merchant']
    : ['Staff', 'Developer', 'System', 'Organization'];

  typeOptions(): UserType[] {
    return this.editingUser() ? this.types : this.createTypes;
  }

  typeLocked(): boolean {
    const t = this.form().type;
    return this.editingUser() != null && (t === 'System' || t === 'Organization');
  }

  readonly page = signal(1);
  readonly pageSize = signal(10);
  readonly pageSizeOptions = [5, 10, 20, 50, 100];
  readonly search = signal('');
  readonly roleFilter = signal<string>('');
  readonly statusFilter = signal<string>('');

  readonly users = signal<PagedResult<User> | null>(null);
  readonly roles = signal<RoleDto[]>([]);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);

  readonly totalPages = computed(() =>
    Math.max(1, this.users()?.totalPages ?? 1)
  );

  readonly totalCount = computed(() =>
    this.users()?.totalCount ?? 0
  );

  readonly pageNumbers = computed(() => {
    const total = this.totalPages();
    if (total <= 7) return Array.from({ length: total }, (_, i) => i + 1);
    const cur   = this.page();
    const pages: (number | '…')[] = [1];
    if (cur > 3)              pages.push('…');
    for (let p = Math.max(2, cur - 1); p <= Math.min(total - 1, cur + 1); p++) pages.push(p);
    if (cur < total - 2)      pages.push('…');
    pages.push(total);
    return pages;
  });

  readonly rangeStart = computed(() =>
    this.totalCount() === 0 ? 0 : (this.page() - 1) * this.pageSize() + 1
  );

  readonly rangeEnd = computed(() =>
    Math.min(this.page() * this.pageSize(), this.totalCount())
  );

  readonly detail = signal<UserDetail | null>(null);
  readonly detailOpen = signal(false);
  readonly detailLoading = signal(false);
  readonly detailError = signal<string | null>(null);
  readonly detailRoleTouched = signal(false);
  readonly selectedRoleIds = signal<string[]>([]);
  readonly resetPassword = signal('');
  readonly passwordHint = signal<string | null>(null);

  readonly modalOpen = signal(false);
  readonly editingUser = signal<User | null>(null);
  readonly form = signal<UserForm>({ ...emptyForm });
  readonly modalBusy = signal(false);
  readonly modalError = signal<string | null>(null);

  readonly confirmDelete = signal<User | null>(null);
  readonly deleteBusy = signal(false);

  ngOnInit(): void {
    void this.loadRoles();
    void this.loadUsers();
  }

  currentUserId(): string | null {
    return this.auth.user()?.id ?? null;
  }

  resetMfa(): void {
    const detail = this.detail();
    if (!detail || !this.canReset) {
      return;
    }
    if (!confirm(`Reset two-factor authentication for ${detail.fullName}? They will have to set it up again.`)) {
      return;
    }

    this.detailLoading.set(true);
    this.detailError.set(null);
    this.api.post<UserDetail>(`users/${detail.id}/mfa/reset`, {}).subscribe({
      next: (res) => {
        this.detail.set(res.data);
        this.detailLoading.set(false);
        void this.loadUsers();
      },
      error: (err) => {
        this.detailError.set(ApiService.errorMessage(err));
        this.detailLoading.set(false);
      }
    });
  }

  hasPermission(code: string): boolean {
    return this.auth.hasPermission(code);
  }

  roleName(id: string): string {
    return this.roles().find((r) => r.id === id)?.name ?? 'Unknown role';
  }

  roleNames(ids: string[]): string[] {
    return ids.map((id) => this.roleName(id)).sort();
  }

  fmtDate(value: string | null): string {
    if (!value) return '—';
    return new Date(value).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' });
  }

  initials(name: string): string {
    return name.split(/\s+/).map((part) => part[0]).slice(0, 2).join('').toUpperCase();
  }

  valueOf(event: Event): string {
    return (event.target as HTMLInputElement | HTMLSelectElement).value;
  }

  setFormField(field: keyof UserForm, value: string): void {
    this.form.update((f) => ({ ...f, [field]: value }));
  }

  onSearch(): void { this.page.set(1); void this.loadUsers(); }
  onFilterChange(): void { this.page.set(1); void this.loadUsers(); }

  onPageSizeChange(size: string): void {
    this.pageSize.set(Number(size));
    this.page.set(1);
    void this.loadUsers();
  }

  goToPage(p: number | '…'): void {
    if (p === '…') return;
    this.page.set(Math.min(Math.max(1, p), this.totalPages()));
    void this.loadUsers();
  }

  prevPage(): void {
    if (this.page() > 1) {
      this.page.update((p) => p - 1);
      void this.loadUsers();
    }
  }

  nextPage(): void {
    if (this.page() < this.totalPages()) {
      this.page.update((p) => p + 1);
      void this.loadUsers();
    }
  }

  loadRoles(): void {
    this.api.get<RoleDto[]>('roles').pipe(catchError(() => of(null))).subscribe((res) => {
      if (res?.data) this.roles.set(res.data);
    });
  }

  loadUsers(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.get<PagedResult<User>>('users', {
      page: this.page(),
      pageSize: this.pageSize(),
      search: this.search() || (undefined as never),
      roleId: this.roleFilter() || undefined,
      type: this.isMerchantUsers ? 'Merchant' : undefined,
      excludeType: this.isMerchantUsers ? undefined : 'Merchant',
      status: this.statusFilter() || undefined
    }).subscribe({
      next: (res) => { this.users.set(res.data); this.loading.set(false); },
      error: (err) => { this.error.set(ApiService.errorMessage(err)); this.loading.set(false); }
    });
  }

  openView(user: User): void {
    this.detailError.set(null);
    this.detailLoading.set(true);
    this.resetPassword.set('');
    this.passwordHint.set(null);
    this.detailRoleTouched.set(false);
    this.detailOpen.set(true);
    this.api.get<UserDetail>(`users/${user.id}`).subscribe({
      next: (res) => {
        this.detail.set(res.data);
        // UserDetailDto returns `roles: RoleDto[]`, not `roleIds` — extract IDs from the roles array.
        this.selectedRoleIds.set(res.data?.roles?.map((r) => r.id) ?? []);
        this.detailLoading.set(false);
      },
      error: (err) => { this.detailError.set(ApiService.errorMessage(err)); this.detailLoading.set(false); }
    });
  }

  closeView(): void { this.detailOpen.set(false); this.detail.set(null); }

  toggleDetailRole(roleId: string): void {
    const current = this.selectedRoleIds();
    this.selectedRoleIds.set(current.includes(roleId) ? current.filter((id) => id !== roleId) : [...current, roleId]);
    this.detailRoleTouched.set(true);
  }

  saveDetailRoles(): void {
    const detail = this.detail();
    if (!detail || !this.canManageRoles) return;
    this.detailLoading.set(true);
    this.detailError.set(null);
    this.api.put<UserDetail>(`users/${detail.id}/roles`, { roleIds: this.selectedRoleIds() }).subscribe({
      next: (res) => {
        this.detail.set(res.data);
        this.selectedRoleIds.set(res.data?.roles?.map((r) => r.id) ?? []);
        this.detailRoleTouched.set(false);
        this.detailLoading.set(false);
        this.toast.success('User roles updated successfully.');
        void this.loadUsers();
      },
      error: (err) => {
        this.detailLoading.set(false);
        this.toast.error(ApiService.errorMessage(err), 'Failed to Update Roles');
      }
    });
  }

  saveResetPassword(): void {
    const detail = this.detail();
    const password = this.resetPassword();
    if (!detail || !password || this.detailLoading()) return;
    this.detailLoading.set(true);
    this.detailError.set(null);
    this.api.post<UserDetail>(`users/${detail.id}/password`, { newPassword: password }).subscribe({
      next: (res) => {
        this.detail.set(res.data);
        this.resetPassword.set('');
        this.passwordHint.set('Password reset — hand it over securely.');
        this.detailLoading.set(false);
        this.toast.success('Password updated successfully.');
        void this.loadUsers();
      },
      error: (err) => {
        this.detailLoading.set(false);
        this.toast.error(ApiService.errorMessage(err), 'Failed to Reset Password');
      }
    });
  }

  openCreate(): void {
    this.editingUser.set(null);
    this.form.set({ ...emptyForm, type: this.isMerchantUsers ? 'Merchant' : 'Staff' });
    this.modalError.set(null);
    this.modalBusy.set(false);
    this.modalOpen.set(true);
  }

  openEdit(user: User): void {
    this.editingUser.set(user);
    this.form.set({ fullName: user.fullName, phone: user.phone, email: user.email ?? '', type: user.type, status: user.status, password: '', roleIds: [...user.roleIds] });
    this.modalError.set(null);
    this.modalBusy.set(false);
    this.modalOpen.set(true);
  }

  closeModal(): void { if (this.modalBusy()) return; this.modalOpen.set(false); }

  toggleFormRole(roleId: string): void {
    const current = this.form().roleIds;
    this.form.update((f) => ({ ...f, roleIds: current.includes(roleId) ? current.filter((id) => id !== roleId) : [...current, roleId] }));
  }

  submitModal(): void {
    const form = this.form();
    const editing = this.editingUser();
    if (this.modalBusy()) return;
    if (!editing && form.roleIds.length === 0) {
      this.toast.error('At least one role is required.', 'Validation Error');
      return;
    }
    this.modalBusy.set(true);
    this.modalError.set(null);
    if (editing) {
      this.api.put<UserDetail>(`users/${editing.id}`, { phone: form.phone.trim(), email: form.email.trim() || null, fullName: form.fullName, type: form.type, status: form.status }).subscribe({
        next: () => {
          this.modalBusy.set(false);
          this.modalOpen.set(false);
          this.toast.success('User updated successfully.');
          void this.loadUsers();
        },
        error: (err) => {
          this.modalBusy.set(false);
          this.toast.error(ApiService.errorMessage(err), 'Failed to Update User');
        }
      });
      return;
    }
    this.api.post<UserDetail>('users', { phone: form.phone.trim(), email: form.email.trim() || null, fullName: form.fullName, type: form.type, status: form.status, password: form.password, roleIds: form.roleIds }).subscribe({
      next: () => {
        this.modalBusy.set(false);
        this.modalOpen.set(false);
        this.toast.success('User created successfully.');
        void this.loadUsers();
      },
      error: (err) => {
        this.modalBusy.set(false);
        this.toast.error(ApiService.errorMessage(err), 'Failed to Create User');
      }
    });
  }

  requestDelete(user: User): void { this.confirmDelete.set(user); }
  cancelDelete(): void { this.confirmDelete.set(null); }

  confirmDeleteUser(): void {
    const user = this.confirmDelete();
    if (!user || this.deleteBusy()) return;
    this.deleteBusy.set(true);
    this.api.delete(`users/${user.id}`).subscribe({
      next: () => {
        this.deleteBusy.set(false);
        this.confirmDelete.set(null);
        if (this.detail()?.id === user.id) this.closeView();
        this.toast.success('User deleted successfully.');
        void this.loadUsers();
      },
      error: (err) => {
        this.deleteBusy.set(false);
        this.confirmDelete.set(null);
        this.toast.error(ApiService.errorMessage(err), 'Cannot Delete User');
      }
    });
  }
}
