import { Component, HostListener, inject } from '@angular/core';

import { AuthService } from '../../core/services/auth.service';
import { LayoutService } from '../layout.service';
import { ModeService, PortalMode } from '../../core/services/mode.service';

@Component({
  selector: 'app-topbar',
  imports: [],
  templateUrl: './topbar.html',
  styleUrl: './topbar.scss'
})
export class Topbar {
  private readonly auth = inject(AuthService);
  protected readonly layout = inject(LayoutService);
  private readonly modeService = inject(ModeService);

  readonly user = this.auth.user;
  readonly roles = this.auth.roles;
  readonly isDemo = this.auth.isDemo;
  readonly isTestMode = this.modeService.isTestMode;
  readonly portalMode = this.modeService.mode;
  readonly canAccessLiveMode = this.modeService.canAccessLiveMode;
  readonly merchant = this.auth.currentMerchant;

  readonly today = new Date().toLocaleDateString('en-GB', {
    weekday: 'short',
    year: 'numeric',
    month: 'short',
    day: 'numeric'
  });

  protected showLogoutConfirm = false;

  setMode(target: PortalMode): void {
    if (target === 'live' && !this.canAccessLiveMode()) {
      return;
    }
    this.modeService.setMode(target);
  }

  toggleMode(): void {
    this.modeService.toggleMode();
  }

  initials(): string {
    const name = this.user()?.fullName ?? '?';
    return name.split(/\s+/).map((part) => part[0]).slice(0, 2).join('').toUpperCase();
  }

  confirmLogout(): void {
    this.showLogoutConfirm = true;
  }

  cancelLogout(): void {
    this.showLogoutConfirm = false;
  }

  proceedLogout(): void {
    this.showLogoutConfirm = false;
    this.auth.logout();
  }

  @HostListener('window:keydown.escape')
  onEscape(): void {
    if (this.showLogoutConfirm) {
      this.cancelLogout();
    }
  }
}