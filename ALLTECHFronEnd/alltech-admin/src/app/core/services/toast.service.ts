import { Injectable, signal } from '@angular/core';

export interface Toast {
  id: number;
  message: string;
  type: 'success' | 'error' | 'info';
  title?: string;
}

@Injectable({ providedIn: 'root' })
export class ToastService {
  private counter = 0;
  private lastMessage = '';
  private lastTime = 0;
  readonly toasts = signal<Toast[]>([]);

  show(message: string, type: Toast['type'] = 'info', title?: string, duration = 4500): void {
    if (!message) return;
    const now = Date.now();
    // Debounce duplicate identical messages within 1.5s
    if (this.lastMessage === message && now - this.lastTime < 1500) {
      return;
    }
    this.lastMessage = message;
    this.lastTime = now;

    const id = ++this.counter;
    this.toasts.update((t) => [...t, { id, message, type, title }]);
    setTimeout(() => this.dismiss(id), duration);
  }

  dismiss(id: number): void {
    this.toasts.update((t) => t.filter((x) => x.id !== id));
  }

  success(msg: string, title = 'Success'): void {
    this.show(msg, 'success', title);
  }

  error(msg: string, title = 'Error'): void {
    this.show(msg, 'error', title);
  }

  info(msg: string, title = 'Information'): void {
    this.show(msg, 'info', title);
  }
}
