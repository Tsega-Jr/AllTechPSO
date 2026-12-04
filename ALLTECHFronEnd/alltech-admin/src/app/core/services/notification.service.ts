import { effect, Injectable, computed, inject, signal } from '@angular/core';
import { ApiService } from './api.service';
import { AuthService } from './auth.service';
import { ToastService } from './toast.service';
import { AdminMerchantListItemDto } from '../../shared/models/admin';
import { PagedResult } from '../../shared/models/identity';

export interface AppNotification {
  id: string; // Merchant ID
  merchantName: string;
  tradingName: string | null;
  status: string;
  tin: string | null;
  createdAtUtc: string;
  title: string;
  message: string;
}

const STORAGE_KEY = 'xpay_seen_application_ids';
const REGISTRATION_STREAM_URL = '/api/v1/admin/merchants/notifications/stream';

@Injectable({ providedIn: 'root' })
export class NotificationService {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);

  private knownSubmittedIds = new Set<string>();
  private streamAbortController: AbortController | null = null;
  private streamGeneration = 0;
  private streamToken: string | null = null;
  private hasInitialized = false;

  readonly notifications = signal<AppNotification[]>([]);
  readonly loading = signal<boolean>(false);

  // Unread count is directly the number of active, unseen submitted applications
  readonly unreadCount = computed(() => this.notifications().length);

  constructor() {
    effect(() => {
      const session = this.auth.currentSession();
      if (!session?.accessToken || this.auth.isExpired() || !this.auth.hasPermission('merchants.view')) {
        this.stopStream();
        this.notifications.set([]);
        this.hasInitialized = false;
        return;
      }

      if (session.accessToken !== this.streamToken) {
        this.stopStream();
        this.streamToken = session.accessToken;
        this.hasInitialized = false;
        this.knownSubmittedIds.clear();
        this.notifications.set([]);
        this.connectToRegistrationStream(session.accessToken, this.streamGeneration);
      }
    });
  }

  private getSeenIds(): Set<string> {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      if (raw) {
        const arr = JSON.parse(raw);
        if (Array.isArray(arr)) {
          return new Set<string>(arr);
        }
      }
    } catch {
      // ignore JSON parse error
    }
    return new Set<string>();
  }

  private saveSeenIds(seenIds: Set<string>): void {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(Array.from(seenIds)));
    } catch {
      // ignore
    }
  }

  refresh(isBackground = false): void {
    if (!isBackground) {
      this.loading.set(true);
    }

    // Query merchants with status=Submitted
    this.api.get<PagedResult<AdminMerchantListItemDto>>('admin/merchants', {
      status: 'Submitted',
      page: 1,
      pageSize: 50,
      sortBy: 'createdAt',
      sortDirection: 'desc'
    }).subscribe({
      next: (res) => {
        const items = res.data?.items ?? [];
        const seenIds = this.getSeenIds();

        // ONLY newly submitted applications that haven't been marked as seen/removed
        const submittedMerchants = items.filter((m) => m.status === 'Submitted');

        const activeList: AppNotification[] = [];
        const newDetections: AdminMerchantListItemDto[] = [];

        for (const m of submittedMerchants) {
          // If the admin already saw and dismissed this application, do not show it
          if (seenIds.has(m.id)) {
            continue;
          }

          const name = m.legalName || m.tradingName || m.name || 'Merchant';

          activeList.push({
            id: m.id,
            merchantName: name,
            tradingName: m.tradingName ?? null,
            status: m.status,
            tin: m.tin ?? null,
            createdAtUtc: m.createdAtUtc,
            title: 'New Application Submitted',
            message: `${name} has submitted a new merchant application.`
          });

          // Detect new applications arriving during this active session
          if (this.hasInitialized && !this.knownSubmittedIds.has(m.id)) {
            newDetections.push(m);
          }
        }

        // Notify with popup toast if new submission arrived
        if (this.hasInitialized && newDetections.length > 0) {
          for (const m of newDetections) {
            const name = m.legalName || m.tradingName || m.name || 'Merchant';
            this.toast.info(
              `New merchant application received from "${name}".`,
              'New Application'
            );
          }
        }

        const activeIds = new Set(activeList.map(item => item.id));
        const liveEvents = this.notifications().filter(
          item => !activeIds.has(item.id) && !seenIds.has(item.id)
        );
        this.knownSubmittedIds = new Set([
          ...submittedMerchants.map(m => m.id),
          ...liveEvents.map(item => item.id)
        ]);
        this.hasInitialized = true;

        this.notifications.set([...liveEvents, ...activeList]);
        this.loading.set(false);
      },
      error: () => {
        this.loading.set(false);
      }
    });
  }

  private connectToRegistrationStream(token: string, generation: number): void {
    const abortController = new AbortController();
    this.streamAbortController = abortController;
    void this.consumeRegistrationStream(token, generation, abortController.signal);
  }

  private async consumeRegistrationStream(
    token: string,
    generation: number,
    signal: AbortSignal
  ): Promise<void> {
    let retryDelayMs = 1000;
    let hasConnected = false;

    while (generation === this.streamGeneration && !signal.aborted) {
      try {
        const response = await fetch(REGISTRATION_STREAM_URL, {
          headers: { Authorization: `Bearer ${token}`, Accept: 'text/event-stream' },
          signal
        });
        if (!response.ok) {
          if (response.status === 401 || response.status === 403) {
            console.error(`Merchant notification stream rejected the request (${response.status}).`);
            return;
          }
          throw new Error(`Merchant notification stream failed (${response.status}).`);
        }
        if (!response.body) {
          throw new Error('Merchant notification stream returned no response body.');
        }
        this.refresh(hasConnected);
        hasConnected = true;

        const reader = response.body.getReader();
        const decoder = new TextDecoder();
        let buffer = '';
        while (!signal.aborted) {
          const { value, done } = await reader.read();
          if (done) break;
          buffer += decoder.decode(value, { stream: true });
          const messages = buffer.split(/\r?\n\r?\n/);
          buffer = messages.pop() ?? '';
          for (const message of messages) {
            this.handleRegistrationMessage(message);
          }
        }
        retryDelayMs = 1000;
        throw new Error('Merchant notification stream disconnected.');
      } catch (error) {
        if (signal.aborted || generation !== this.streamGeneration) return;
        console.error('Merchant notification stream disconnected; reconnecting.', error);
        await new Promise(resolve => setTimeout(resolve, retryDelayMs));
        retryDelayMs = Math.min(retryDelayMs * 2, 30000);
      }
    }
  }

  private handleRegistrationMessage(message: string): void {
    let eventName = '';
    const data: string[] = [];
    for (const line of message.split(/\r?\n/)) {
      if (line.startsWith('event:')) eventName = line.slice(6).trim();
      else if (line.startsWith('data:')) data.push(line.slice(5).trim());
    }
    if (eventName !== 'merchant-registered' || data.length === 0) return;

    try {
      const event = JSON.parse(data.join('\n')) as {
        id: string;
        name: string;
        legalName: string | null;
        tradingName: string | null;
        status: string;
        tin: string | null;
        createdAtUtc: string;
      };
      if (!event.id || this.getSeenIds().has(event.id) ||
          this.notifications().some(item => item.id === event.id)) {
        return;
      }

      const name = event.legalName || event.tradingName || event.name || 'Merchant';
      this.notifications.update(items => [{
        id: event.id,
        merchantName: name,
        tradingName: event.tradingName,
        status: event.status,
        tin: event.tin,
        createdAtUtc: event.createdAtUtc,
        title: 'New Application Submitted',
        message: `${name} has submitted a new merchant application.`
      }, ...items]);
      this.knownSubmittedIds.add(event.id);

      if (this.hasInitialized) {
        this.toast.info(`New merchant application received from "${name}".`, 'New Application');
      }
    } catch (error) {
      console.error('Could not parse merchant registration event.', error);
    }
  }

  private stopStream(): void {
    this.streamGeneration++;
    this.streamAbortController?.abort();
    this.streamAbortController = null;
    this.streamToken = null;
  }

  /**
   * When an application is seen (clicked or dismissed), permanently remove it from the notification list.
   */
  markAsSeen(id: string): void {
    const seenIds = this.getSeenIds();
    seenIds.add(id);
    this.saveSeenIds(seenIds);

    // Remove from the active notification list
    this.notifications.update((list) => list.filter((item) => item.id !== id));
  }

  /**
   * Clears/removes all current notifications from the list.
   */
  markAllAsSeen(): void {
    const seenIds = this.getSeenIds();
    const current = this.notifications();
    for (const item of current) {
      seenIds.add(item.id);
    }
    this.saveSeenIds(seenIds);

    // Empty active list
    this.notifications.set([]);
  }
}
