import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import { LayoutService } from '../../core/services/layout.service';
import { APPROVAL_ACCESS } from '../../features/approvals/approval-format';
import { FEE_ASSIGNMENTS_VIEW, FEE_AUDIT, FEE_VIEW } from '../../features/fees/fee-format';

/** `permission` may list several codes; any one of them shows the item. */
interface NavItem { label: string; path: string; permission?: string | string[]; exact?: boolean; }
interface NavGroup { title: string; items: NavItem[]; }

@Component({
  selector: 'app-sidebar',
  imports: [RouterLink, RouterLinkActive],
  templateUrl: './sidebar.html',
  styleUrl: './sidebar.scss'
})
export class Sidebar {
  private readonly auth   = inject(AuthService);
  readonly layout         = inject(LayoutService);

  /** Every group starts collapsed; a group's links show only after its title is clicked. */
  private readonly openGroups = signal<Set<string>>(new Set());

  private readonly allGroups: NavGroup[] = [
    {
      title: 'Overview',
      items: [
        { label: 'Dashboard', path: '/' }
      ]
    },
    {
      title: 'Merchant Management',
      items: [
        { label: 'Merchants',              path: '/merchants',              permission: 'merchants.view' },
        { label: 'Merchant Users',         path: '/merchant-users',         permission: 'users.view' },
        { label: 'Integrations',           path: '/merchants/integrations', permission: 'integration.view' },
        { label: 'Merchant Configuration', path: '/merchant-configuration', permission: 'merchants.view' }
      ]
    },
    {
      // Same grouping and order as the UI prototype's "Financial Operations" section.
      title: 'Financial Operations',
      items: [
        { label: 'Transactions',      path: '/transactions',     permission: 'payments.view' },
        { label: 'Payment Attempts',  path: '/payment-attempts', permission: 'payments.view' },
        { label: 'Refunds',           path: '/refunds',          permission: 'payments.view' },
        { label: 'Payouts',           path: '/payouts',          permission: 'settlement.view' },
        { label: 'Settlements',       path: '/settlements',      permission: 'settlement.view' },
        { label: 'Schedules',         path: '/schedules',        permission: 'settlement.view' },
        { label: 'Reconciliation',    path: '/reconciliation',   permission: 'settlement.view' },
        { label: 'Ledger',            path: '/ledger',           permission: 'payments.view' },
        { label: 'Disputes',             path: '/disputes',              permission: 'payments.view' },
        { label: 'Financial Exceptions',  path: '/financial-exceptions',  permission: 'payments.view' }
      ]
    },
    {
      title: 'Providers',
      items: [
        { label: 'Providers', path: '/providers', permission: 'providers.view' }
      ]
    },
    {
      title: 'Financial Configuration',
      items: [
        { label: 'Fee Dashboard',              path: '/fees',             permission: FEE_VIEW, exact: true },
        { label: 'Fee Plans',                  path: '/fees/plans',       permission: FEE_VIEW },
        { label: 'Fee Version History',        path: '/fees/versions',    permission: FEE_VIEW },
        { label: 'Merchant Fee Assignments',   path: '/fees/assignments', permission: FEE_ASSIGNMENTS_VIEW },
        { label: 'Merchant Fee Overrides',     path: '/fees/overrides',   permission: FEE_VIEW },
        { label: 'Provider Fee Configuration', path: '/fees/providers',   permission: FEE_VIEW },
        { label: 'Fee Approval Queue',         path: '/fees/approvals',   permission: APPROVAL_ACCESS },
        { label: 'Fee Change Audit',           path: '/fees/audit',       permission: FEE_AUDIT }
      ]
    },
    {
      title: 'Risk',
      items: [
        { label: 'Risk Dashboard', path: '/risk', permission: 'payments.view' }
      ]
    },
    {
      title: 'Approvals & Workflows',
      items: [
        { label: 'Approval Queue',      path: '/approvals',            permission: APPROVAL_ACCESS, exact: true },
        { label: 'My Requests',         path: '/approvals/mine',       permission: APPROVAL_ACCESS },
        { label: 'Approval Policies',   path: '/approvals/policies',   permission: APPROVAL_ACCESS },
        { label: 'Workflow Management', path: '/approvals/workflows',  permission: APPROVAL_ACCESS },
        { label: 'Execution History',   path: '/approvals/executions', permission: APPROVAL_ACCESS },
        { label: 'Failed Operations',   path: '/approvals/failed',     permission: APPROVAL_ACCESS }
      ]
    },
    {
      title: 'Administration',
      items: [
        { label: 'Staff Users',            path: '/users',                  permission: 'users.view' },
        { label: 'Roles',                  path: '/roles',                  permission: 'roles.view' },
        { label: 'Audit Logs',             path: '/audit',                  permission: 'audit.view' },
        { label: 'System Settings',        path: '/settings',               permission: 'system_settings.view' },
        { label: 'Configuration Versions', path: '/configuration-versions', permission: 'configuration.view' },
        { label: 'Feature Flags',          path: '/feature-flags',          permission: 'feature_flags.view' },
        { label: 'Operational Alerts',     path: '/alerts',                 permission: 'operational_alerts.view' },
        { label: 'Document Types',         path: '/document-types',         permission: 'system_settings.view' }
      ]
    },
    {
      title: 'System',
      items: [
        { label: 'API Health',     path: '/system/health',        permission: 'system.health' },
        { label: 'Notifications',  path: '/system/notifications', permission: 'system.notifications' }
      ]
    }
  ];

  /** Only groups (and items within them) the current user has permission to see. */
  readonly visibleGroups = computed<NavGroup[]>(() => {
    return this.allGroups
      .map(group => ({
        ...group,
        items: group.items.filter(item => this.canSee(item))
      }))
      .filter(group => group.items.length > 0);
  });

  private canSee(item: NavItem): boolean {
    if (!item.permission) return true;
    const codes = Array.isArray(item.permission) ? item.permission : [item.permission];
    return codes.some(code => this.auth.hasPermission(code));
  }

  isOpen(title: string): boolean { return this.openGroups().has(title); }

  toggleGroup(title: string): void {
    this.openGroups.update(open => {
      const next = new Set(open);
      next.has(title) ? next.delete(title) : next.add(title);
      return next;
    });
  }
}
