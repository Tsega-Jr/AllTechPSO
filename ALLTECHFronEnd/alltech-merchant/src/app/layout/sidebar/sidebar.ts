import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';

import { AuthService } from '../../core/services/auth.service';
import { ModeService } from '../../core/services/mode.service';
import { LayoutService } from '../layout.service';

export interface NavItem {
  label: string;
  path: string;
  icon: string;
  permission?: string;
}

export interface NavSection {
  title: string;
  path?: string;
  icon?: string;
  permission?: string;
  items?: NavItem[];
}

@Component({
  selector: 'app-sidebar',
  imports: [RouterLink, RouterLinkActive],
  templateUrl: './sidebar.html',
  styleUrl: './sidebar.scss'
})
export class Sidebar {
  private readonly modeService = inject(ModeService);
  private readonly authService = inject(AuthService);
  protected readonly layout = inject(LayoutService);
  private readonly openGroups = signal<Set<string>>(new Set(['Account', 'Payment Tools', 'Business Management', 'Developer']));

  readonly isTestMode = this.modeService.isTestMode;

  readonly sections: NavSection[] = [
    {
      title: 'Dashboard',
      path: '/dashboard',
      icon: 'dashboard',
      permission: 'merchant.dashboard.view'
    },
    {
      title: 'Developer Dashboard',
      path: '/developer/dashboard',
      icon: 'developer-dashboard',
      permission: 'merchant.apilogs.view'
    },
    {
      title: 'Account',
      items: [
        { label: 'Account', path: '/account', icon: 'account', permission: 'merchant.settings.view' },
        { label: 'Balance', path: '/balance', icon: 'balance', permission: 'merchant.settlements.view' },
        { label: 'Transactions', path: '/transactions', icon: 'transactions', permission: 'merchant.transactions.view' },
        { label: 'Refund', path: '/refund', icon: 'refund', permission: 'merchant.refunds.view' },
        { label: 'Customers', path: '/customers', icon: 'customers', permission: 'merchant.customers.view' },
        { label: 'Payouts', path: '/payouts', icon: 'payouts', permission: 'merchant.settlements.view' }
      ]
    },
    {
      title: 'Payment Tools',
      items: [
        { label: 'Payment Links', path: '/payment-links', icon: 'payment-links', permission: 'merchant.paymentlinks.view' }
      ]
    },
    {
      title: 'Business Management',
      items: [
        { label: 'User & Roles', path: '/users', icon: 'users', permission: 'merchant.users.manage' },
        { label: 'Settings', path: '/settings', icon: 'setting', permission: 'merchant.settings.view' }
      ]
    },
    {
      title: 'Reports',
      path: '/reports',
      icon: 'reports',
      permission: 'merchant.reports.view'
    },
    {
      title: 'Developer',
      items: [
        { label: 'API Keys', path: '/developer/api-keys', icon: 'api-keys', permission: 'merchant.apikeys.view' },
        { label: 'Webhooks', path: '/developer/webhooks', icon: 'webhooks', permission: 'merchant.webhooks.view' },
        { label: 'API Logs', path: '/developer/api-logs', icon: 'api-logs', permission: 'merchant.apilogs.view' },
        { label: 'Sandbox', path: '/developer/sandbox', icon: 'sandbox', permission: 'merchant.sandbox.view' }
      ]
    }
  ];

  readonly visibleSections = computed(() => {
    const isOwner = this.authService.isMerchantOwner();
    const hasMainDashboard = this.authService.hasPermission('merchant.dashboard.view');
    const hasDevDashboard = this.authService.hasPermission('merchant.apilogs.view');

    return this.sections
      .map((section) => {
        if (section.items) {
          const visibleItems = section.items.filter(
            (item) => !item.permission || this.authService.hasPermission(item.permission)
          );
          return { ...section, items: visibleItems };
        }
        return section;
      })
      .filter((section) => {
        if (section.items) {
          return section.items.length > 0;
        }
        if (section.path === '/developer/dashboard') {
          return !isOwner && !hasMainDashboard && hasDevDashboard;
        }
        if (section.path === '/dashboard') {
          return hasMainDashboard;
        }
        return !section.permission || this.authService.hasPermission(section.permission);
      });
  });


  isOpen(title: string): boolean {
    return this.openGroups().has(title);
  }

  toggleGroup(title: string): void {
    this.openGroups.update((open) => {
      const next = new Set(open);
      if (next.has(title)) {
        next.delete(title);
      } else {
        next.add(title);
      }
      return next;
    });
  }
}