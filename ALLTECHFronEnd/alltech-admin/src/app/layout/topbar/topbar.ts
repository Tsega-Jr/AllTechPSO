import { RouterLink } from '@angular/router';
import { Component, ElementRef, HostListener, inject, signal } from '@angular/core';
import { Router } from '@angular/router';

import { AuthService } from '../../core/services/auth.service';
import { LayoutService } from '../../core/services/layout.service';
import { AppNotification, NotificationService } from '../../core/services/notification.service';

@Component({
  selector: 'app-topbar',
  imports: [RouterLink],
  templateUrl: './topbar.html',
  styleUrl: './topbar.scss'
})
export class Topbar {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly el = inject(ElementRef);
  readonly layout = inject(LayoutService);
  readonly notif = inject(NotificationService);

  readonly user = this.auth.user;
  readonly roles = this.auth.roles;
  readonly today = new Date().toLocaleDateString('en-GB', {
    weekday: 'short',
    year: 'numeric',
    month: 'short',
    day: 'numeric'
  });

  readonly confirmingLogout = signal(false);
  readonly notificationsOpen = signal(false);

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent): void {
    if (!this.notificationsOpen()) return;
    const clickedInside = this.el.nativeElement.contains(event.target);
    if (!clickedInside) {
      this.notificationsOpen.set(false);
    }
  }

  toggleNotifications(): void {
    this.notificationsOpen.update((open) => !open);
  }

  closeNotifications(): void {
    this.notificationsOpen.set(false);
  }

  openNotification(item: AppNotification): void {
    this.notif.markAsSeen(item.id);
    this.closeNotifications();
    void this.router.navigate(['/merchants', item.id]);
  }

  dismissNotification(event: MouseEvent, id: string): void {
    event.stopPropagation();
    this.notif.markAsSeen(id);
  }

  viewAllMerchants(): void {
    this.closeNotifications();
    void this.router.navigate(['/merchants']);
  }

  clearAllNotifications(): void {
    this.notif.markAllAsSeen();
  }

  refreshNotifications(event: MouseEvent): void {
    event.stopPropagation();
    this.notif.refresh();
  }

  timeAgo(utcString?: string): string {
    if (!utcString) return '';
    const date = new Date(utcString);
    const now = new Date();
    const diffSec = Math.floor((now.getTime() - date.getTime()) / 1000);

    if (diffSec < 60) return 'Just now';
    const diffMin = Math.floor(diffSec / 60);
    if (diffMin < 60) return `${diffMin}m ago`;
    const diffHour = Math.floor(diffMin / 60);
    if (diffHour < 24) return `${diffHour}h ago`;
    const diffDays = Math.floor(diffHour / 24);
    if (diffDays === 1) return 'Yesterday';
    if (diffDays < 7) return `${diffDays}d ago`;
    return date.toLocaleDateString('en-GB', { month: 'short', day: 'numeric' });
  }

  initials(): string {
    const name = this.user()?.fullName ?? '?';
    return name.split(/\s+/).map((part) => part[0]).slice(0, 2).join('').toUpperCase();
  }

  requestLogout(): void  { this.confirmingLogout.set(true);  }
  cancelLogout():  void  { this.confirmingLogout.set(false); }

  confirmLogout(): void {
    this.confirmingLogout.set(false);
    this.auth.logout();
    void this.router.navigate(['/auth/login']);
  }
}