import { Injectable, inject } from '@angular/core';
import { Router } from '@angular/router';

import { AuthService } from './auth.service';

const IDLE_TIMEOUT_MS = 15 * 60 * 1000;

/**
 * Ends the session after inactivity (idle timeout) as a second layer on top of
 * the absolute JWT lifetime. Any pointer/keyboard/scroll activity resets the timer.
 */
@Injectable({ providedIn: 'root' })
export class SessionTimeoutService {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  private timer: ReturnType<typeof setTimeout> | null = null;
  private listenersAttached = false;

  start(): void {
    this.attachListeners();
    this.schedule();
  }

  private schedule(): void {
    this.clear();
    this.timer = setTimeout(() => this.expire(), IDLE_TIMEOUT_MS);
  }

  private expire(): void {
    if (!this.auth.isAuthenticated()) {
      return;
    }

    this.auth.logout(false);
    void this.router.navigate(['/auth/login'], { queryParams: { expired: '1' } });
  }

  private attachListeners(): void {
    if (this.listenersAttached) {
      return;
    }

    this.listenersAttached = true;
    const reset = () => this.schedule();
    window.addEventListener('pointerdown', reset);
    window.addEventListener('keydown', reset);
    window.addEventListener('scroll', reset, { passive: true });
  }

  private clear(): void {
    if (this.timer !== null) {
      clearTimeout(this.timer);
      this.timer = null;
    }
  }
}