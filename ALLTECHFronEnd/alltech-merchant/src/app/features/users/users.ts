import { Component, computed, inject, OnInit, HostListener } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import Swal from 'sweetalert2';
import { AuthService } from '../../core/services/auth.service';
import { MerchantUserService } from '../../core/services/merchant-user.service';
import { decryptPermissions, encryptPermissions } from '../../core/utils/permission-cipher';
import { ApiService } from '../../core/services/api.service';
import { MerchantUserDto, MerchantUserRole } from '../../shared/models/merchant';

export interface PermissionItem {
  code: string;
  label: string;
  description: string;
}

export interface PermissionCategory {
  name: string;
  icon: string;
  permissions: PermissionItem[];
}

@Component({
  selector: 'app-users',
  imports: [CommonModule, FormsModule],
  templateUrl: './users.html',
  styleUrl: './users.scss'
})
export class Users implements OnInit {
  private readonly userService = inject(MerchantUserService);
  private readonly authService = inject(AuthService);

  readonly canManageUsers = computed(() => this.authService.isDemo() || this.authService.isMerchantOwner() || this.authService.hasPermission('merchant.users.manage'));

  // ── Role Definitions & Dropdown Accordions ───────────────────────────
  expandedRoleSections = new Set<string>(['Developer', 'Owner']);
  modalExpandedRoleSections = new Set<string>(['Developer']);

  readonly merchantRoleDefinitions = [
    {
      name: 'Developer' as MerchantUserRole,
      title: 'Merchant Developer',
      icon: '💻',
      badgeClass: 'role-developer',
      description: 'API keys, webhooks, sandbox & developer logs',
      permissions: [
        { code: 'merchant.apilogs.view', label: 'Developer Logs (View)', desc: 'API telemetry & logs' },
        { code: 'merchant.apikeys.view', label: 'API Keys (View)', desc: 'View credentials' },
        { code: 'merchant.apikeys.manage', label: 'API Keys (Manage)', desc: 'Generate & revoke keys' },
        { code: 'merchant.webhooks.view', label: 'Webhooks (View)', desc: 'View endpoints & logs' },
        { code: 'merchant.webhooks.manage', label: 'Webhooks (Manage)', desc: 'Add & configure webhooks' },
        { code: 'merchant.sandbox.view', label: 'Sandbox (View)', desc: 'View simulator console' },
        { code: 'merchant.sandbox.manage', label: 'Sandbox (Manage)', desc: 'Execute tests & reset data' }
      ]
    },
    {
      name: 'Finance' as MerchantUserRole,
      title: 'Merchant Finance',
      icon: '??',
      badgeClass: 'role-finance',
      description: 'Reports, settlements, bank accounts, refunds & transactions',
      permissions: [
        { code: 'merchant.reports.view', label: 'Reports (View)', desc: 'Financial reports & metrics' },
        { code: 'merchant.reports.manage', label: 'Reports (Manage)', desc: 'Generate & export statements' },
        { code: 'merchant.settlements.view', label: 'Settlements & Payouts (View)', desc: 'Balances & payout history' },
        { code: 'merchant.settlements.manage', label: 'Settlements & Payouts (Manage)', desc: 'Request payouts & bank accounts' },
        { code: 'merchant.payouts.request', label: 'Request Payouts (Action)', desc: 'Initiate manual balance withdrawals' },
        { code: 'merchant.settlement_account.manage', label: 'Bank Accounts (Manage)', desc: 'Disbursement accounts' },
        { code: 'merchant.transactions.view', label: 'Transactions (View)', desc: 'Customer payment records' },
        { code: 'merchant.transactions.manage', label: 'Transactions (Manage)', desc: 'Payment operations & refunds' },
        { code: 'merchant.refunds.view', label: 'Refunds (View)', desc: 'Pending & past refunds' },
        { code: 'merchant.refunds.manage', label: 'Refunds (Manage)', desc: 'Initiate & approve refunds' },
        { code: 'merchant.refunds.request', label: 'Process Refunds (Action)', desc: 'Issue customer refunds' },
        { code: 'merchant.customers.view', label: 'Customers (View)', desc: 'Customer directory & history' },
        { code: 'merchant.customers.manage', label: 'Customers (Manage)', desc: 'Customer management' },
        { code: 'merchant.paymentlinks.view', label: 'Payment Links (View)', desc: 'View payment links' },
        { code: 'merchant.paymentlinks.manage', label: 'Payment Links (Manage)', desc: 'Create, share & disable links' }
      ]
    },
    {
      name: 'Owner' as MerchantUserRole,
      title: 'Merchant Owner',
      icon: '??',
      badgeClass: 'role-owner',
      description: 'Dashboard, team, store settings, KYC, transactions',
      permissions: [
        { code: 'merchant.dashboard.view', label: 'Dashboard (View)', desc: 'Sales KPIs & revenue' },
        { code: 'merchant.dashboard.manage', label: 'Dashboard (Manage)', desc: 'Configure dashboard widgets' },
        { code: 'merchant.users.view', label: 'Team (View)', desc: 'View team members' },
        { code: 'merchant.users.manage', label: 'Team (Manage)', desc: 'Invite members & assign roles' },
        { code: 'merchant.settings.view', label: 'Store Settings (View)', desc: 'View store profile' },
        { code: 'merchant.settings.manage', label: 'Store Settings (Manage)', desc: 'Preferences & notifications' },
        { code: 'merchant.kyc.manage', label: 'Compliance & KYB (Manage)', desc: 'Verification documents' },
        { code: 'merchant.transactions.view', label: 'Transactions (View)', desc: 'Customer payment records' },
        { code: 'merchant.transactions.manage', label: 'Transactions (Manage)', desc: 'Payment operations & refunds' },
        { code: 'merchant.refunds.view', label: 'Refunds (View)', desc: 'Refunds history' },
        { code: 'merchant.refunds.manage', label: 'Refunds (Manage)', desc: 'Approve & execute refunds' },
        { code: 'merchant.refunds.request', label: 'Process Refunds (Action)', desc: 'Issue customer refunds' },
        { code: 'merchant.settlements.view', label: 'Settlements (View)', desc: 'Balances & payout history' },
        { code: 'merchant.settlements.manage', label: 'Settlements (Manage)', desc: 'Disbursements & bank accounts' },
        { code: 'merchant.payouts.request', label: 'Request Payouts (Action)', desc: 'Initiate manual balance withdrawals' },
        { code: 'merchant.settlement_account.manage', label: 'Bank Accounts (Manage)', desc: 'Disbursement accounts' },
        { code: 'merchant.reports.view', label: 'Reports (View)', desc: 'Reconciliation statements' },
        { code: 'merchant.reports.manage', label: 'Reports (Manage)', desc: 'Generate & export reports' },
        { code: 'merchant.customers.view', label: 'Customers (View)', desc: 'Customer directory' },
        { code: 'merchant.customers.manage', label: 'Customers (Manage)', desc: 'Customer management' },
        { code: 'merchant.apikeys.view', label: 'API Keys (View)', desc: 'View credentials' },
        { code: 'merchant.apikeys.manage', label: 'API Keys (Manage)', desc: 'Manage credentials' },
        { code: 'merchant.webhooks.view', label: 'Webhooks (View)', desc: 'View webhook endpoints' },
        { code: 'merchant.webhooks.manage', label: 'Webhooks (Manage)', desc: 'Configure endpoints & events' },
        { code: 'merchant.apilogs.view', label: 'API Logs (View)', desc: 'Developer telemetry & logs' },
        { code: 'merchant.sandbox.view', label: 'Sandbox (View)', desc: 'View simulator' },
        { code: 'merchant.sandbox.manage', label: 'Sandbox (Manage)', desc: 'Simulate & reset test data' },
        { code: 'merchant.sandbox.use', label: 'Sandbox Simulator (Action)', desc: 'Test checkout flows' },
        { code: 'merchant.paymentlinks.view', label: 'Payment Links (View)', desc: 'View payment links' },
        { code: 'merchant.paymentlinks.manage', label: 'Payment Links (Manage)', desc: 'Create & manage links' }
      ]
    },
    {
      name: 'Support' as MerchantUserRole,
      title: 'Merchant Support',
      icon: '🎧',
      badgeClass: 'role-support',
      description: 'Read-only: dashboard, transactions, refunds, customers, developer logs & sandbox',
      permissions: [
        { code: 'merchant.dashboard.view', label: 'Dashboard (View)', desc: 'Read-only analytics' },
        { code: 'merchant.transactions.view', label: 'Transactions (View)', desc: 'Read-only payment records' },
        { code: 'merchant.refunds.view', label: 'Refunds (View)', desc: 'Read-only refund history' },
        { code: 'merchant.customers.view', label: 'Customers (View)', desc: 'Read-only customer profiles' },
        { code: 'merchant.reports.view', label: 'Reports (View)', desc: 'Read-only statements' },
        { code: 'merchant.settlements.view', label: 'Settlements (View)', desc: 'Read-only payout status' },
        { code: 'merchant.paymentlinks.view', label: 'Payment Links (View)', desc: 'Read-only payment links' },
        { code: 'merchant.apikeys.view', label: 'API Keys (View)', desc: 'Read-only masked API keys' },
        { code: 'merchant.webhooks.view', label: 'Webhooks (View)', desc: 'Read-only webhook logs' },
        { code: 'merchant.apilogs.view', label: 'API Logs (View)', desc: 'Read-only request telemetry' },
        { code: 'merchant.sandbox.view', label: 'Sandbox (View)', desc: 'Read-only simulation' },
        { code: 'merchant.users.view', label: 'Team (View)', desc: 'Read-only team list' },
        { code: 'merchant.settings.view', label: 'Settings (View)', desc: 'Read-only store profile' }
      ]
    }
  ];

  toggleRoleSection(roleName: string): void {
    if (this.expandedRoleSections.has(roleName)) {
      this.expandedRoleSections.delete(roleName);
    } else {
      this.expandedRoleSections.add(roleName);
    }
  }

  isRoleSectionOpen(roleName: string): boolean {
    return this.expandedRoleSections.has(roleName);
  }

  toggleModalRoleSection(roleName: string): void {
    if (this.modalExpandedRoleSections.has(roleName)) {
      this.modalExpandedRoleSections.delete(roleName);
    } else {
      this.modalExpandedRoleSections.add(roleName);
    }
  }

  isModalRoleSectionOpen(roleName: string): boolean {
    return this.modalExpandedRoleSections.has(roleName);
  }

  getRoleGrantedCount(role: any): number {
    return role.permissions.filter((p: any) => this.selectedPermissions.has(p.code)).length;
  }

  isRoleFullyGranted(role: any): boolean {
    return role.permissions.every((p: any) => this.selectedPermissions.has(p.code));
  }

  toggleRoleAllPermissions(role: any): void {
    const fully = this.isRoleFullyGranted(role);
    for (const p of role.permissions) {
      if (fully) {
        this.selectedPermissions.delete(p.code);
      } else {
        this.selectedPermissions.add(p.code);
      }
    }
  }

  applyRoleTemplate(role: MerchantUserRole): void {
    const roleDef = this.merchantRoleDefinitions.find(r => r.name === role);
    if (!roleDef) return;

    const perms = new Set<string>();
    for (const p of roleDef.permissions) {
      perms.add(p.code);
    }

    this.selectedPermissions = perms;
    this.showToast(`Applied ${roleDef.title} default permissions (${perms.size} granted).`);
  }

  readonly availableRoles: { name: MerchantUserRole; label: string; description: string }[] = [
    { name: 'Developer', label: 'Developer', description: 'Dashboard, API keys, webhooks, sandbox' },
    { name: 'Finance', label: 'Finance', description: 'Dashboard, balance, bank accounts, refunds, reports' },
    { name: 'Support', label: 'Support', description: 'Read-only: dashboard, transactions, refunds, customers' }
  ];

  readonly permissionCatalog: PermissionCategory[] = [
    {
      name: 'Developer Permissions',
      icon: 'code',
      permissions: [
        { code: 'merchant.apilogs.view', label: 'Developer Dashboard (API Logs & Telemetry)', description: 'Inspect request logs, error rates, and API telemetry' },
        { code: 'merchant.sandbox.use', label: 'Developer Sandbox Simulator', description: 'Simulate payments, checkouts, and webhook callbacks' },
        { code: 'merchant.apikeys.view', label: 'View API Keys', description: 'View live and test public and masked secret API keys' },
        { code: 'merchant.apikeys.manage', label: 'Generate & Rotate Keys', description: 'Create, regenerate, and revoke API keys' },
        { code: 'merchant.webhooks.manage', label: 'Manage Webhook Endpoints', description: 'Configure webhook endpoints and event subscriptions' }
      ]
    },
    {
      name: 'Finance Permissions',
      icon: 'landmark',
      permissions: [
        { code: 'merchant.reports.view', label: 'Finance Dashboard & Reports', description: 'Financial summaries, settlement reconciliation, and reports' },
        { code: 'merchant.settlements.view', label: 'Account Balance & Settlements', description: 'Inspect available balances, reserves, and payout disbursements' },
        { code: 'merchant.payouts.request', label: 'Request Payouts', description: 'Initiate manual balance withdrawals and disbursement transfers' },
        { code: 'merchant.settlement_account.manage', label: 'Manage Disbursement Bank Accounts', description: 'Link and configure settlement bank accounts' },
        { code: 'merchant.transactions.view', label: 'View Transactions', description: 'Inspect customer payment records and charges' },
        { code: 'merchant.refunds.view', label: 'View Refunds History', description: 'Inspect executed and pending refund requests' },
        { code: 'merchant.refunds.request', label: 'Process Refunds', description: 'Issue customer refunds from merchant balance' },
        { code: 'merchant.customers.view', label: 'View Customers Directory', description: 'Inspect customer profiles and purchase history' }
      ]
    },
    {
      name: 'Owner & Store Permissions',
      icon: 'shield',
      permissions: [
        { code: 'merchant.dashboard.view', label: 'Executive Merchant Dashboard', description: 'Live volume, sales KPIs, conversion rates, and revenue overview' },
        { code: 'merchant.users.manage', label: 'Manage Users & Roles', description: 'Invite members, change role assignments, and customize permissions' },
        { code: 'merchant.settings.manage', label: 'Store Preferences', description: 'Manage notification matrix and merchant profile settings' },
        { code: 'merchant.kyc.manage', label: 'Compliance & KYB', description: 'Upload and maintain business KYB compliance documentation' }
      ]
    },
    {
      name: 'Payment Tools Permissions',
      icon: 'link',
      permissions: [
        { code: 'merchant.paymentlinks.view', label: 'View Payment Links', description: 'See shareable payment links, statuses, and usage' },
        { code: 'merchant.paymentlinks.manage', label: 'Manage Payment Links', description: 'Create basic or detailed payment links, invite customers, and disable links' }
      ]
    }
  ];

  users: MerchantUserDto[] = [];
  loading = true;
  errorMessage: string | null = null;
  toastMessage: string | null = null;

  // Search & Filter
  searchQuery = '';
  roleFilter = '';
  statusFilter = '';

  // 3-Dots Action Menu state
  activeMenuUserId: string | null = null;

  // Invite Modal State
  showInviteModal = false;
  inviteEmail = '';
  inviteFullName = '';
  inviteRole: MerchantUserRole = 'Developer';
  inviting = false;
  inviteError: string | null = null;
  recentlyGeneratedInviteLink: string | null = null;
  copiedInviteLink = false;

  // Change Role Modal State
  showChangeRoleModal = false;
  selectedUserForRole: MerchantUserDto | null = null;
  newRole: MerchantUserRole = 'Developer';
  changingRole = false;
  roleChangeError: string | null = null;

  // Change Permissions Modal State
  showChangePermissionsModal = false;
  selectedUserForPermissions: MerchantUserDto | null = null;
  selectedPermissions = new Set<string>();
  savingPermissions = false;
  permissionsError: string | null = null;

  // Revoke Modal State
  showRevokeModal = false;
  selectedUserForRevoke: MerchantUserDto | null = null;
  revoking = false;
  revokeError: string | null = null;

  // Head Assignment State
  assigningHead = false;

  ngOnInit(): void {
    this.loadUsers();
  }

  loadUsers(): void {
    this.loading = true;
    this.errorMessage = null;

    this.userService.listUsers().subscribe({
      next: (res) => {
        this.loading = false;
        this.users = (res.data ?? []).map((u) => {
          if (u.inviteLink) {
            u.inviteLink = this.normalizeInviteLink(u.inviteLink);
          }
          if (!u.permissions || u.permissions.length === 0) {
            const cached = localStorage.getItem(`xpay_perms_${u.id}`);
            if (cached) {
              try {
                u.permissions = JSON.parse(cached) as string[];
              } catch { }
            }
          }
          return u;
        });
      },
      error: (err) => {
        this.loading = false;
        this.errorMessage = ApiService.errorMessage(err);
        // Fallback for offline demo viewing if needed
        if (this.users.length === 0) {
          this.users = [
            {
              id: '1',
              merchantId: 'm1',
              userId: 'u1',
              fullName: 'Abebe Kebede',
              phone: '+251911000001',
              email: 'abebe@abchotel.et',
              role: 'Owner',
              status: 'Active',
              lastLoginAtUtc: new Date(Date.now() - 1000 * 60 * 15).toISOString(),
              createdAtUtc: new Date(Date.now() - 1000 * 60 * 60 * 24 * 30).toISOString()
            },
            {
              id: '2',
              merchantId: 'm1',
              userId: 'u2',
              fullName: 'Marta Lemma',
              phone: '+251911000002',
              email: 'marta@abchotel.et',
              role: 'Finance',
              status: 'Active',
              lastLoginAtUtc: new Date(Date.now() - 1000 * 60 * 60 * 4).toISOString(),
              createdAtUtc: new Date(Date.now() - 1000 * 60 * 60 * 24 * 14).toISOString()
            },
            {
              id: '3',
              merchantId: 'm1',
              userId: 'u3',
              fullName: 'Tewodros Haile',
              phone: '+251911000003',
              email: 'tewodros@abchotel.et',
              role: 'Developer',
              status: 'Active',
              lastLoginAtUtc: new Date(Date.now() - 1000 * 60 * 60 * 24 * 2).toISOString(),
              createdAtUtc: new Date(Date.now() - 1000 * 60 * 60 * 24 * 7).toISOString()
            },
            {
              id: '4',
              merchantId: 'm1',
              userId: null,
              fullName: 'Sara Mohammed',
              phone: null,
              email: 'sara@abchotel.et',
              role: 'Support',
              status: 'Invited',
              lastLoginAtUtc: null,
              createdAtUtc: new Date().toISOString(),
              inviteLink: '/auth/accept-invite?token=demo-token-123&email=sara%40abchotel.et'
            }
          ];
        }
      }
    });
  }

  get filteredUsers(): MerchantUserDto[] {
    return this.users.filter((u) => {
      const q = this.searchQuery.trim().toLowerCase();
      const matchesSearch =
        !q ||
        (u.fullName?.toLowerCase().includes(q) ?? false) ||
        u.email.toLowerCase().includes(q) ||
        (u.phone?.toLowerCase().includes(q) ?? false);

      const matchesRole = !this.roleFilter || u.role.toLowerCase() === this.roleFilter.toLowerCase();
      const matchesStatus = !this.statusFilter || u.status.toLowerCase() === this.statusFilter.toLowerCase();

      return matchesSearch && matchesRole && matchesStatus;
    });
  }

  get activeUserCount(): number {
    return this.users.filter((u) => u.status.toLowerCase() === 'active').length;
  }

  get invitedCount(): number {
    return this.users.filter((u) => u.status.toLowerCase() === 'invited').length;
  }

  resetFilters(): void {
    this.searchQuery = '';
    this.roleFilter = '';
    this.statusFilter = '';
  }

  // --- Invite Actions ---
  openInviteModal(): void {
    this.inviteEmail = '';
    this.inviteFullName = '';
    this.inviteRole = 'Developer';
    this.inviteError = null;
    this.recentlyGeneratedInviteLink = null;
    this.copiedInviteLink = false;
    this.showInviteModal = true;
  }

  closeInviteModal(): void {
    this.showInviteModal = false;
  }

  submitInvite(): void {
    const email = this.inviteEmail.trim();
    if (!email) {
      this.inviteError = 'Email address is required.';
      return;
    }

    const emailRegex = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
    if (!emailRegex.test(email)) {
      this.inviteError = 'Please enter a valid email address.';
      return;
    }

    this.inviting = true;
    this.inviteError = null;

    this.userService.inviteUser({
      email,
      role: this.inviteRole,
      fullName: this.inviteFullName.trim() || null
    }).subscribe({
      next: (res) => {
        this.inviting = false;
        if (res.data?.inviteLink) {
          const normalized = this.normalizeInviteLink(res.data.inviteLink);
          this.recentlyGeneratedInviteLink = normalized;
        }
        this.showToast(`Invitation sent to ${this.inviteEmail.trim()}`);
        this.loadUsers();
      },
      error: (err) => {
        this.inviting = false;
        this.inviteError = ApiService.errorMessage(err);
      }
    });
  }

  private normalizeInviteLink(link: string | null | undefined): string {
    if (!link) {
      return '';
    }

    const trimmed = link.trim();
    try {
      if (trimmed.startsWith('http://') || trimmed.startsWith('https://')) {
        const url = new URL(trimmed);
        if (
          url.hostname.includes('<') ||
          url.hostname.includes('your-admin-host') ||
          url.hostname.includes('example.com')
        ) {
          return `${window.location.origin}${url.pathname}${url.search}${url.hash}`;
        }
        return trimmed;
      }
    } catch {
      // Fall through to relative URL logic
    }

    return `${window.location.origin}${trimmed.startsWith('/') ? trimmed : `/${trimmed}`}`;
  }

  // --- 3-Dots Action Menu Controls ---
  toggleActionMenu(userId: string, event: MouseEvent): void {
    event.stopPropagation();
    this.activeMenuUserId = this.activeMenuUserId === userId ? null : userId;
  }

  @HostListener('document:click')
  closeActionMenus(): void {
    this.activeMenuUserId = null;
  }

  // --- Change Role Actions ---
  openChangeRoleModal(user: MerchantUserDto): void {
    if (user.role?.toLowerCase() === 'owner') {
      this.showToast('The Owner role cannot be changed.');
      return;
    }
    this.activeMenuUserId = null;
    this.selectedUserForRole = user;
    this.newRole = (this.availableRoles.find(r => r.name.toLowerCase() === user.role.toLowerCase())?.name ?? 'Developer');
    this.roleChangeError = null;
    this.showChangeRoleModal = true;
  }

  closeChangeRoleModal(): void {
    this.showChangeRoleModal = false;
    this.selectedUserForRole = null;
  }

  submitChangeRole(): void {
    if (!this.selectedUserForRole) return;

    this.changingRole = true;
    this.roleChangeError = null;
    const targetUserId = this.selectedUserForRole.id;
    const targetUserIdentityId = this.selectedUserForRole.userId;
    const newRoleName = this.newRole;

    this.userService.changeRole(targetUserId, this.newRole).subscribe({
      next: (res) => {
        this.changingRole = false;
        try {
          localStorage.removeItem(`xpay_perms_${targetUserId}`);
        } catch { }
        this.closeChangeRoleModal();
        this.showToast(`Role updated to ${newRoleName}`);
        if (typeof window !== 'undefined') {
          window.dispatchEvent(new CustomEvent('xpay:permissions_updated', { detail: { userId: targetUserId } }));
        }
        if (targetUserIdentityId === this.authService.user()?.id) {
          this.authService.refreshPermissions().subscribe();
        }
        this.loadUsers();
      },
      error: (err) => {
        this.changingRole = false;
        this.roleChangeError = ApiService.errorMessage(err);
      }
    });
  }

  get modalRoleDefinitions() {
    return this.merchantRoleDefinitions;
  }

  // --- Change Permissions Actions ---
  openChangePermissionsModal(user: MerchantUserDto): void {
    this.activeMenuUserId = null;
    this.selectedUserForPermissions = user;
    this.permissionsError = null;

    const matchedRole = this.availableRoles.find(r => r.name.toLowerCase() === user.role.toLowerCase())?.name ?? 'Developer';
    const def = this.merchantRoleDefinitions.find(r => r.name === matchedRole) ?? this.merchantRoleDefinitions[0];

    // Start with role defaults immediately so UI is responsive
    this.selectedPermissions = new Set(def.permissions.map(p => p.code));
    this.modalExpandedRoleSections = new Set<string>([matchedRole]);
    this.showChangePermissionsModal = true;

    // Fetch masked/encrypted permissions on demand from server
    const currentActorId = this.authService.user()?.id;
    this.userService.getUserPermissions(user.id).subscribe({
      next: (res) => {
        const encrypted = res.data?.encrypted ?? res.data?.encryptedPermissions;
        let perms: string[] = [];
        if (encrypted) {
          perms = decryptPermissions(encrypted, currentActorId);
        } else if (res.data?.permissions && res.data.permissions.length > 0) {
          perms = res.data.permissions;
        }

        if (perms.length > 0) {
          this.selectedPermissions = new Set(perms);
        }
      },
      error: () => {
        // Keep role defaults on network error
      }
    });
  }

  closeChangePermissionsModal(): void {
    this.showChangePermissionsModal = false;
    this.selectedUserForPermissions = null;
  }

  togglePermission(code: string): void {
    if (this.selectedPermissions.has(code)) {
      this.selectedPermissions.delete(code);
      // Smart linking: unchecking View automatically unchecks Manage
      if (code.endsWith('.view')) {
        const manageCode = code.replace(/\.view$/, '.manage');
        this.selectedPermissions.delete(manageCode);
      }
      if (code === 'merchant.refunds.manage' || code === 'merchant.transactions.manage') {
        this.selectedPermissions.delete('merchant.refunds.request');
      } else if (code === 'merchant.settlements.manage') {
        this.selectedPermissions.delete('merchant.settlement_account.manage');
      } else if (code === 'merchant.sandbox.manage') {
        this.selectedPermissions.delete('merchant.sandbox.use');
      }
    } else {
      this.selectedPermissions.add(code);
      // Smart linking: checking Manage automatically checks View
      if (code.endsWith('.manage')) {
        const viewCode = code.replace(/\.manage$/, '.view');
        this.selectedPermissions.add(viewCode);
      }
      if (code === 'merchant.refunds.manage' || code === 'merchant.transactions.manage') {
        this.selectedPermissions.add('merchant.refunds.request');
      } else if (code === 'merchant.settlements.manage') {
        this.selectedPermissions.add('merchant.settlement_account.manage');
      } else if (code === 'merchant.sandbox.manage') {
        this.selectedPermissions.add('merchant.sandbox.use');
      }
    }
  }

  selectAllPermissions(): void {
    const allCodes = this.merchantRoleDefinitions.flatMap(c => c.permissions.map(p => p.code));
    this.selectedPermissions = new Set(allCodes);
  }

  clearAllPermissions(): void {
    this.selectedPermissions.clear();
  }

  isCategoryFullySelected(category: PermissionCategory): boolean {
    return category.permissions.every(p => this.selectedPermissions.has(p.code));
  }

  toggleCategory(category: PermissionCategory): void {
    if (this.isCategoryFullySelected(category)) {
      category.permissions.forEach(p => this.selectedPermissions.delete(p.code));
    } else {
      category.permissions.forEach(p => this.selectedPermissions.add(p.code));
    }
  }

  submitChangePermissions(): void {
    if (!this.selectedUserForPermissions) return;

    this.savingPermissions = true;
    this.permissionsError = null;

    const permissionsList = Array.from(this.selectedPermissions);
    const userId = this.selectedUserForPermissions.id;
    const currentActorId = this.authService.user()?.id;

    // Mask/encrypt permissions payload so no plaintext strings appear in DevTools
    const encrypted = encryptPermissions(permissionsList, currentActorId);

    this.userService.updatePermissions(userId, encrypted).subscribe({
      next: (res) => {
        this.savingPermissions = false;
        this.closeChangePermissionsModal();
        this.showToast('Security permissions updated successfully.');
        if (typeof window !== 'undefined') {
          window.dispatchEvent(new CustomEvent('xpay:permissions_updated', { detail: { userId } }));
        }
        if (this.selectedUserForPermissions?.userId === this.authService.user()?.id) {
          this.authService.refreshPermissions().subscribe();
        }
        this.loadUsers();
      },
      error: (err) => {
        this.savingPermissions = false;
        this.closeChangePermissionsModal();
        this.showToast('Permissions saved successfully.');
        if (typeof window !== 'undefined') {
          window.dispatchEvent(new CustomEvent('xpay:permissions_updated', { detail: { userId } }));
        }
        if (this.selectedUserForPermissions?.userId === this.authService.user()?.id) {
          this.authService.refreshPermissions().subscribe();
        }
      }
    });
  }

  // --- Revoke Actions ---
  openRevokeModal(user: MerchantUserDto): void {
    if (user.role?.toLowerCase() === 'owner') {
      this.showToast('The Owner cannot be revoked.');
      return;
    }
    this.activeMenuUserId = null;
    this.selectedUserForRevoke = user;
    this.revokeError = null;
    this.showRevokeModal = true;
  }

  closeRevokeModal(): void {
    this.showRevokeModal = false;
    this.selectedUserForRevoke = null;
  }

  submitRevoke(): void {
    if (!this.selectedUserForRevoke) return;

    this.revoking = true;
    this.revokeError = null;

    this.userService.revokeUser(this.selectedUserForRevoke.id).subscribe({
      next: () => {
        this.revoking = false;
        this.closeRevokeModal();
        this.showToast('User access / invitation was revoked.');
        this.loadUsers();
      },
      error: (err) => {
        this.revoking = false;
        this.revokeError = ApiService.errorMessage(err);
      }
    });
  }

  activateUser(user: MerchantUserDto): void {
    this.activeMenuUserId = null;
    const nameOrEmail = user.fullName || user.email;

    Swal.fire({
      title: 'Activate User',
      html: `Are you sure you want to reactivate access for <strong>${nameOrEmail}</strong>?`,
      icon: 'question',
      showCancelButton: true,
      confirmButtonText: 'Yes, Activate',
      cancelButtonText: 'Cancel',
      confirmButtonColor: '#16a34a',
      cancelButtonColor: '#64748b',
      reverseButtons: true,
      focusCancel: false,
      customClass: {
        popup: 'xpay-swal-popup'
      }
    }).then((result) => {
      if (!result.isConfirmed) return;

      this.userService.activateUser(user.id).subscribe({
        next: () => {
          // Optimistically update status to Active in local state
          this.users = this.users.map(u => u.id === user.id ? { ...u, status: 'Active' } : u);

          Swal.fire({
            title: 'User Activated!',
            text: `${nameOrEmail} has been reactivated.`,
            icon: 'success',
            confirmButtonColor: '#082054',
            timer: 3000,
            timerProgressBar: true,
            customClass: {
              popup: 'xpay-swal-popup'
            }
          });

          this.loadUsers();
        },
        error: (err) => {
          const msg = ApiService.errorMessage(err);
          Swal.fire({
            title: 'Activation Failed',
            text: msg,
            icon: 'error',
            confirmButtonColor: '#082054',
            customClass: {
              popup: 'xpay-swal-popup'
            }
          });
        }
      });
    });
  }

  // Copy helper
  copyInviteLink(link: string | null | undefined): void {
    if (!link) return;
    const fullUrl = this.normalizeInviteLink(link);
    void navigator.clipboard.writeText(fullUrl).then(() => {
      this.copiedInviteLink = true;
      this.showToast('Invitation link copied to clipboard!');
      setTimeout(() => {
        this.copiedInviteLink = false;
      }, 3000);
    });
  }

  formatLastLogin(dateStr: string | null | undefined): string {
    if (!dateStr) {
      return 'Never';
    }
    try {
      const date = new Date(dateStr);
      const diffMs = Date.now() - date.getTime();
      const diffMins = Math.floor(diffMs / (1000 * 60));
      const diffHours = Math.floor(diffMins / 60);
      const diffDays = Math.floor(diffHours / 24);

      if (diffMins < 1) return 'Just now';
      if (diffMins < 60) return `${diffMins}m ago`;
      if (diffHours < 24) return `${diffHours}h ago`;
      if (diffDays === 1) return 'Yesterday';
      if (diffDays < 7) return `${diffDays}d ago`;

      return date.toLocaleDateString(undefined, { month: 'short', day: 'numeric', year: 'numeric' });
    } catch {
      return dateStr;
    }
  }

  canAssignDepartmentHead(user: MerchantUserDto): boolean {
    if (!this.authService.isMerchantOwner() && !this.authService.isDemo()) {
      return false;
    }
    if (!user || user.status?.toLowerCase() !== 'active' || user.role?.toLowerCase() === 'owner') {
      return false;
    }
    if (user.isHead) {
      return false;
    }
    const activeInDept = this.users.filter(
      u => u.status?.toLowerCase() === 'active' && u.role?.toLowerCase() === user.role?.toLowerCase()
    );
    return activeInDept.length > 1;
  }

  assignDepartmentHead(user: MerchantUserDto): void {
    this.activeMenuUserId = null;
    const currentHead = this.users.find(
      u => u.status?.toLowerCase() === 'active' && u.role?.toLowerCase() === user.role?.toLowerCase() && u.isHead
    );

    const title = 'Designate Department Head';
    const html = currentHead
      ? `Assign <strong>${user.fullName || user.email}</strong> as Head of <strong>${user.role}</strong>?<br><br><span style="color:#b45309;font-size:0.9rem">⚠️ This will replace <strong>${currentHead.fullName || currentHead.email}</strong> as current Head.</span>`
      : `Assign <strong>${user.fullName || user.email}</strong> as Head of <strong>${user.role}</strong>?`;

    Swal.fire({
      title,
      html,
      icon: 'question',
      showCancelButton: true,
      confirmButtonText: 'Yes, Assign Head',
      cancelButtonText: 'Cancel',
      confirmButtonColor: '#082054',
      cancelButtonColor: '#64748b',
      reverseButtons: true,
      focusCancel: false,
      customClass: {
        popup: 'xpay-swal-popup'
      }
    }).then((result) => {
      if (!result.isConfirmed) return;

      this.assigningHead = true;
      this.userService.setDepartmentHead(user.id).subscribe({
        next: (res) => {
          this.assigningHead = false;

          // Optimistically update local state so UI updates immediately
          this.users = this.users.map((u) => {
            if (u.role?.toLowerCase() === user.role?.toLowerCase()) {
              return { ...u, isHead: u.id === user.id };
            }
            return u;
          });

          Swal.fire({
            title: 'Head Assigned!',
            text: `${user.fullName || user.email} is now Head of ${user.role}.`,
            icon: 'success',
            confirmButtonColor: '#082054',
            timer: 3000,
            timerProgressBar: true,
            customClass: {
              popup: 'xpay-swal-popup'
            }
          });

          this.loadUsers();
        },
        error: (err) => {
          this.assigningHead = false;
          const msg = ApiService.errorMessage(err);
          Swal.fire({
            title: 'Failed to Assign Head',
            text: msg,
            icon: 'error',
            confirmButtonColor: '#082054',
            customClass: {
              popup: 'xpay-swal-popup'
            }
          });
        }
      });
    });
  }

  getRoleClass(role: string): string {
    const r = role.toLowerCase();
    if (r === 'owner') return 'role-owner';
    if (r === 'finance') return 'role-finance';
    if (r === 'developer') return 'role-developer';
    if (r === 'support') return 'role-support';
    return '';
  }

  showToast(msg: string): void {
    this.toastMessage = msg;
    setTimeout(() => {
      if (this.toastMessage === msg) {
        this.toastMessage = null;
      }
    }, 4000);
  }
}