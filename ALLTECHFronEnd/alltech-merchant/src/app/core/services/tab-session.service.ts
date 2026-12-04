import { Injectable, inject, signal } from '@angular/core';
import { Router } from '@angular/router';

export const ACTIVE_TAB_KEY = 'xpay_merchant_active_tab_id';
export const ACTIVE_TAB_TS_KEY = 'xpay_merchant_active_tab_ts';
export const TAB_CHANNEL_NAME = 'xpay_merchant_tab_channel';
export const SESSION_KEY = 'xpay_merchant_session';
export const MERCHANT_PROFILE_KEY = 'xpay_merchant_profile';

export interface TabSessionMessage {
  type: 'TAKEOVER' | 'LOGOUT';
  tabId: string;
  timestamp: number;
}

/**
 * Enforces a single active merchant application session per browser.
 * Only one tab is active at a time. When a new tab opens or is duplicated,
 * it takes over ownership and silently terminates the previous tab's session
 * without displaying any blocking warnings or error dialogs.
 */
@Injectable({ providedIn: 'root' })
export class TabSessionService {
  private readonly router = inject(Router);

  // Unique identifier for this specific tab instance
  readonly tabId: string = this.generateTabId();
  readonly isActive = signal<boolean>(true);

  private channel: BroadcastChannel | null = null;
  private storageListener: ((e: StorageEvent) => void) | null = null;
  private focusListener: (() => void) | null = null;
  private isTerminated = false;
  private onSupersededCallback: (() => void) | null = null;

  registerSupersededHandler(callback: () => void): void {
    this.onSupersededCallback = callback;
  }

  init(): void {
    if (typeof window === 'undefined') {
      return;
    }

    try {
      sessionStorage.setItem('xpay_current_tab_id', this.tabId);
    } catch { }

    // Setup modern cross-tab BroadcastChannel
    if (typeof BroadcastChannel !== 'undefined') {
      try {
        this.channel = new BroadcastChannel(TAB_CHANNEL_NAME);
        this.channel.onmessage = (event: MessageEvent<TabSessionMessage>) => {
          this.handleIncomingMessage(event.data);
        };
      } catch {
        this.channel = null;
      }
    }

    // Storage event listener acts as a reliable cross-tab fallback
    this.storageListener = (e: StorageEvent) => {
      if (e.key === ACTIVE_TAB_KEY && e.newValue && e.newValue !== this.tabId) {
        this.handleSuperseded();
      } else if (e.key === SESSION_KEY && !e.newValue) {
        this.handleSuperseded();
      }
    };
    window.addEventListener('storage', this.storageListener);

    // Re-verify on window focus or visibility change
    this.focusListener = () => {
      this.verifyActiveState();
    };
    window.addEventListener('focus', this.focusListener);
    document.addEventListener('visibilitychange', this.focusListener);

    // Claim active status immediately for this tab
    this.claimActiveTab();
  }

  claimActiveTab(): void {
    if (typeof window === 'undefined') {
      return;
    }

    this.isTerminated = false;
    this.isActive.set(true);

    try {
      localStorage.setItem(ACTIVE_TAB_KEY, this.tabId);
      localStorage.setItem(ACTIVE_TAB_TS_KEY, String(Date.now()));
    } catch { }

    this.broadcastMessage({
      type: 'TAKEOVER',
      tabId: this.tabId,
      timestamp: Date.now()
    });
  }

  isActiveTab(): boolean {
    if (typeof window === 'undefined') {
      return true;
    }

    if (this.isTerminated) {
      return false;
    }

    // Always allow auth routes (login, forgot-password, etc.) to operate without being blocked
    if (this.router.url.startsWith('/auth')) {
      return true;
    }

    try {
      const active = localStorage.getItem(ACTIVE_TAB_KEY);
      if (active && active !== this.tabId) {
        this.handleSuperseded();
        return false;
      }
    } catch { }

    return this.isActive();
  }

  verifyActiveState(): void {
    if (typeof window === 'undefined') {
      return;
    }

    if (!this.isActiveTab()) {
      this.handleSuperseded();
    }
  }

  handleSuperseded(): void {
    if (this.isTerminated) {
      return;
    }

    this.isTerminated = true;
    this.isActive.set(false);

    // Silently terminate this tab's session without touching shared localStorage
    if (this.onSupersededCallback) {
      this.onSupersededCallback();
    } else {
      if (!this.router.url.startsWith('/auth/login')) {
        void this.router.navigate(['/auth/login']);
      }
    }
  }

  notifyLogout(): void {
    this.broadcastMessage({
      type: 'LOGOUT',
      tabId: this.tabId,
      timestamp: Date.now()
    });
  }

  private handleIncomingMessage(data: TabSessionMessage | null): void {
    if (!data) return;

    if (data.type === 'TAKEOVER' && data.tabId !== this.tabId) {
      this.handleSuperseded();
    } else if (data.type === 'LOGOUT') {
      this.handleSuperseded();
    }
  }

  private broadcastMessage(message: TabSessionMessage): void {
    if (this.channel) {
      try {
        this.channel.postMessage(message);
      } catch { }
    }
  }

  private generateTabId(): string {
    if (typeof crypto !== 'undefined' && crypto.randomUUID) {
      return crypto.randomUUID();
    }
    return `tab_${Math.random().toString(36).substring(2, 11)}_${Date.now()}`;
  }
}
