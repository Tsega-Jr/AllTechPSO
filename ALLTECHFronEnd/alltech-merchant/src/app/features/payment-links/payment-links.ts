import { Component, OnInit, inject, signal, computed } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';

export interface PaymentLinkLineItem {
  label: string;
  amountMinorUnits: number;
  quantity: number;
}

export interface PaymentLinkInvite {
  id: string;
  name: string | null;
  email: string | null;
  phone: string | null;
  status: string;
  error: string | null;
  sentAtUtc?: string | null;
}

/** Response of the link checkout call (Merchant BFF -> POST /api/v1/payments/payment-links/{slug}/checkout). */
export interface PaymentLinkCheckout {
  intentId: string;
  checkoutUrl: string;
  title: string;
  amount: number;
  currency: string;
}

export interface PaymentLink {
  id: string;
  slug: string;
  url: string;
  title: string;
  description: string | null;
  mode: string;
  amount: number;
  currency: string;
  itemType: string | null;
  itemTypeOther: string | null;
  lineItems: PaymentLinkLineItem[];
  status: string;
  expiresAtUtc: string | null;
  maxUses: number | null;
  usesCount: number;
  lastUsedAtUtc: string | null;
  invites: PaymentLinkInvite[];
  createdAtUtc: string;
}

interface LineItemRow {
  label: string;
  quantity: number;
  unitPrice: string;
}

interface InviteRow {
  name: string;
  email: string;
  phone: string;
}

@Component({
  selector: 'app-payment-links',
  standalone: true,
  imports: [FormsModule, CommonModule],
  templateUrl: './payment-links.html',
  styleUrl: './payment-links.scss'
})
export class PaymentLinks implements OnInit {
  private readonly api = inject(ApiService);
  private readonly authService = inject(AuthService);

  protected readonly isLoading = signal(false);
  protected readonly isSubmitting = signal(false);
  protected readonly toastMessage = signal<string | null>(null);
  protected readonly links = signal<PaymentLink[]>([]);
  protected readonly selectedLink = signal<PaymentLink | null>(null);
  protected created: PaymentLink | null = null;

  // Search & Filter
  protected readonly searchQuery = signal('');
  protected readonly statusFilter = signal<'ALL' | 'ACTIVE' | 'DISABLED' | 'EXPIRED'>('ALL');

  protected mode: 'basic' | 'detailed' = 'basic';

  // Shared form fields
  protected amount = '';
  protected currency = 'ETB';
  protected title = '';

  // Detailed-only fields
  protected description = '';
  protected itemType = 'product';
  protected itemTypeOther = '';
  protected lineItems: LineItemRow[] = [{ label: '', quantity: 1, unitPrice: '' }];
  protected expiresAt = '';
  protected maxUses = '';
  protected invites: InviteRow[] = [{ name: '', email: '', phone: '' }];

  readonly itemTypes = [
    { value: 'product', label: 'Product' },
    { value: 'service', label: 'Service' },
    { value: 'donation', label: 'Donation' },
    { value: 'subscription', label: 'Subscription' },
    { value: 'invoice', label: 'Invoice' },
    { value: 'event_ticket', label: 'Event Ticket' },
    { value: 'other', label: 'Other' }
  ];

  readonly currencies = ['ETB', 'USD', 'EUR', 'GBP', 'KES'];

  get canManage(): boolean {
    return this.authService.isDemo() || this.authService.isMerchantOwner() || (!this.authService.isMerchantSupport() && (this.authService.hasPermission('merchant.paymentlinks.manage') || this.authService.hasPermission('merchant.payment_links.manage')));
  }

  protected readonly filteredLinks = computed(() => {
    const query = this.searchQuery().trim().toLowerCase();
    const filter = this.statusFilter();
    let result = this.links();

    if (filter !== 'ALL') {
      result = result.filter(l => l.status.toUpperCase() === filter);
    }

    if (query) {
      result = result.filter(l =>
        (l.title && l.title.toLowerCase().includes(query)) ||
        (l.slug && l.slug.toLowerCase().includes(query)) ||
        (l.url && l.url.toLowerCase().includes(query)) ||
        (l.itemType && l.itemType.toLowerCase().includes(query)) ||
        (l.description && l.description.toLowerCase().includes(query))
      );
    }

    return result;
  });

  ngOnInit(): void {
    this.loadLinks();
  }

  setMode(mode: 'basic' | 'detailed'): void {
    this.mode = mode;
  }

  loadLinks(): void {
    this.isLoading.set(true);
    // Merchant BFF: GET /api/v1/merchants/me/payment-links (delegates to Payment.Api)
    this.api.get<PaymentLink[]>('merchants/me/payment-links').subscribe({
      next: (res) => {
        const data = res.data ?? [];
        this.links.set(data);
        this.isLoading.set(false);

        // Update selectedLink if currently open
        const current = this.selectedLink();
        if (current) {
          const fresh = data.find(l => l.id === current.id);
          if (fresh) {
            this.selectedLink.set(fresh);
          }
        }
      },
      error: (err) => {
        this.isLoading.set(false);
        this.showToast(ApiService.errorMessage(err));
      }
    });
  }

  /** Live total of the detailed price breakdown, in minor units. */
  get detailedTotal(): number {
    return this.lineItems.reduce((sum, li) => {
      const unit = this.parseAmount(li.unitPrice) * 100;
      const qty = Math.max(1, Math.floor(Number(li.quantity) || 1));
      return sum + Math.round(unit) * qty;
    }, 0);
  }

  get detailedTotalFormatted(): string {
    return this.formatMinor(this.detailedTotal);
  }

  /** Checks if any line item row has non-empty fields. */
  get hasBreakdownEntries(): boolean {
    return this.lineItems.some(li => li.label.trim().length > 0 || this.parseAmount(li.unitPrice) > 0);
  }

  addLineItem(): void {
    this.lineItems.push({ label: '', quantity: 1, unitPrice: '' });
  }

  removeLineItem(index: number): void {
    if (this.lineItems.length > 1) {
      this.lineItems.splice(index, 1);
    } else {
      this.lineItems = [{ label: '', quantity: 1, unitPrice: '' }];
    }
  }

  addInvite(): void {
    this.invites.push({ name: '', email: '', phone: '' });
  }

  removeInvite(index: number): void {
    if (this.invites.length > 1) {
      this.invites.splice(index, 1);
    } else {
      this.invites = [{ name: '', email: '', phone: '' }];
    }
  }

  viewDetails(link: PaymentLink): void {
    this.selectedLink.set(link);

    // Refresh with the authoritative record:
    // GET /api/v1/merchants/me/payment-links/{id}
    this.api.get<PaymentLink>(`merchants/me/payment-links/${link.id}`).subscribe({
      next: (res) => {
        if (res.data && this.selectedLink()?.id === res.data.id) {
          this.selectedLink.set(res.data);
        }
      },
      error: () => {
        // Fall back to the row data already in the list.
      }
    });
  }

  closeDetails(): void {
    this.selectedLink.set(null);
  }

  createLink(): void {
    if (!this.canManage) {
      this.showToast('You do not have permission to create payment links.');
      return;
    }
    const rawManualAmountMinor = Math.round(this.parseAmount(this.amount) * 100);

    let lineItemsPayload: { label: string; amountMinorUnits: number; quantity: number }[] = [];
    let inviteRows: { name: string | null; email: string | null; phone: string | null }[] = [];
    let finalAmountMinor = rawManualAmountMinor;

    if (this.mode === 'basic') {
      if (finalAmountMinor <= 0) {
        this.showToast('Please enter a valid payment amount greater than zero.');
        return;
      }
    } else {
      // Validate detailed mode line items
      for (let i = 0; i < this.lineItems.length; i++) {
        const li = this.lineItems[i];
        const hasLabel = li.label.trim().length > 0;
        const hasPrice = this.parseAmount(li.unitPrice) > 0;

        if (hasLabel && !hasPrice) {
          this.showToast(`Line item #${i + 1} "${li.label.trim()}" needs an amount greater than zero.`);
          return;
        }
        if (!hasLabel && hasPrice) {
          this.showToast(`Line item #${i + 1} has a price but is missing a description.`);
          return;
        }
      }

      lineItemsPayload = this.lineItems
        .filter((li) => li.label.trim().length > 0 && this.parseAmount(li.unitPrice) > 0)
        .map((li) => ({
          label: li.label.trim(),
          amountMinorUnits: Math.round(this.parseAmount(li.unitPrice) * 100),
          quantity: Math.max(1, Math.floor(Number(li.quantity) || 1))
        }));

      if (lineItemsPayload.length > 0) {
        finalAmountMinor = this.detailedTotal;
      } else if (finalAmountMinor <= 0) {
        this.showToast('Please enter an amount or add at least one valid price breakdown line.');
        return;
      }

      if (this.itemType === 'other' && !this.itemTypeOther.trim()) {
        this.showToast("Please describe the item type when 'Other' is selected.");
        return;
      }

      if (this.expiresAt) {
        const expiry = new Date(this.expiresAt).getTime();
        if (isNaN(expiry) || expiry <= Date.now()) {
          this.showToast('Expiry must be a future date and time.');
          return;
        }
      }

      if (this.maxUses.trim() !== '') {
        const maxUses = Math.floor(Number(this.maxUses));
        if (isNaN(maxUses) || maxUses < 1) {
          this.showToast('Max uses must be a positive integer (at least 1).');
          return;
        }
      }

      // Validate invites
      for (let i = 0; i < this.invites.length; i++) {
        const inv = this.invites[i];
        if (this.hasAnyInviteField(inv)) {
          const email = inv.email.trim();
          const phone = inv.phone.trim();
          const displayName = inv.name.trim() || `Invitee #${i + 1}`;

          if (!email && !phone) {
            this.showToast(`${displayName} needs an email address or a phone number.`);
            return;
          }

          if (email && (!email.includes('@') || !email.includes('.') || email.length > 256)) {
            this.showToast(`"${email}" is not a valid email address.`);
            return;
          }

          if (phone) {
            const digits = phone.replace(/\D/g, '');
            if (digits.length < 9) {
              this.showToast(`"${phone}" is not a valid phone number (at least 9 digits required).`);
              return;
            }
          }

          inviteRows.push({
            name: inv.name.trim() || null,
            email: email || null,
            phone: phone || null
          });
        }
      }
    }

    const payload: Record<string, unknown> = {
      mode: this.mode,
      amount: finalAmountMinor,
      currency: this.currency,
      title: this.title.trim() || undefined
    };

    if (this.mode === 'detailed') {
      payload['description'] = this.description.trim() || undefined;
      payload['itemType'] = this.itemType;
      if (this.itemType === 'other') {
        payload['itemTypeOther'] = this.itemTypeOther.trim();
      }
      if (lineItemsPayload.length > 0) {
        payload['lineItems'] = lineItemsPayload;
      }
      if (this.expiresAt) {
        payload['expiresAtUtc'] = new Date(this.expiresAt).toISOString();
      }
      if (this.maxUses.trim() !== '') {
        payload['maxUses'] = Math.floor(Number(this.maxUses));
      }
      if (inviteRows.length > 0) {
        payload['invites'] = inviteRows;
      }
    }

    this.isSubmitting.set(true);
    // Merchant BFF: POST /api/v1/merchants/me/payment-links
    this.api.post<PaymentLink>('merchants/me/payment-links', payload).subscribe({
      next: (res) => {
        this.isSubmitting.set(false);
        this.created = res.data;
        const invited = inviteRows.length;
        this.showToast(
          invited > 0
            ? `Payment link created — ${invited} customer invite${invited > 1 ? 's' : ''} queued.`
            : 'Payment link created and ready to share.'
        );
        this.resetForm();
        this.loadLinks();
      },
      error: (err) => {
        this.isSubmitting.set(false);
        this.showToast(ApiService.errorMessage(err));
      }
    });
  }

  toggleStatus(link: PaymentLink): void {
    if (!this.canManage) {
      this.showToast('You do not have permission to modify payment links.');
      return;
    }
    const next = link.status.toLowerCase() === 'active' ? 'disabled' : 'active';
    // Merchant BFF: POST /api/v1/merchants/me/payment-links/{id}/status
    this.api.post<PaymentLink>(`merchants/me/payment-links/${link.id}/status`, { status: next }).subscribe({
      next: (res) => {
        const updated = res.data ?? { ...link, status: next };
        this.showToast(next === 'disabled' ? 'Payment link disabled.' : 'Payment link activated.');
        if (this.selectedLink()?.id === link.id) {
          this.selectedLink.set(updated);
        }
        this.loadLinks();
      },
      error: (err) => this.showToast(ApiService.errorMessage(err))
    });
  }

  copyUrl(url: string): void {
    if (!url) return;
    if (navigator?.clipboard?.writeText) {
      navigator.clipboard.writeText(url)
        .then(() => this.showToast('Payment link copied to clipboard.'))
        .catch(() => this.fallbackCopy(url));
    } else {
      this.fallbackCopy(url);
    }
  }

  private fallbackCopy(text: string): void {
    try {
      const textarea = document.createElement('textarea');
      textarea.value = text;
      textarea.style.position = 'fixed';
      textarea.style.opacity = '0';
      document.body.appendChild(textarea);
      textarea.select();
      document.execCommand('copy');
      document.body.removeChild(textarea);
      this.showToast('Payment link copied to clipboard.');
    } catch {
      this.showToast('Could not copy link automatically. Please copy the URL manually.');
    }
  }

  /**
   * Mints a checkout session for the link's slug and opens the hosted checkout page.
   * Merchant BFF: POST /api/v1/merchants/me/payment-links/{slug}/checkout
   */
  openCheckout(link: PaymentLink): void {
    if (!link?.slug) {
      this.showToast('This payment link has no slug.');
      return;
    }
    this.api.post<PaymentLinkCheckout>(`merchants/me/payment-links/${link.slug}/checkout`, {}).subscribe({
      next: (res) => {
        const checkoutUrl = res.data?.checkoutUrl;
        if (checkoutUrl) {
          window.open(checkoutUrl, '_blank');
          this.showToast('Checkout session created.');
        } else {
          this.showToast('Checkout session created but no checkout URL was returned.');
        }
      },
      error: (err) => this.showToast(ApiService.errorMessage(err))
    });
  }

  dismissCreated(): void {
    this.created = null;
  }

  formatMinor(value: number | null | undefined): string {
    return ((value ?? 0) / 100).toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  }

  formatDate(value: string | null): string {
    return value ? new Date(value).toLocaleString() : '—';
  }

  invitedCount(link: PaymentLink): number {
    return link.invites?.length ?? 0;
  }

  trackByIndex(index: number): number {
    return index;
  }

  private hasAnyInviteField(inv: InviteRow): boolean {
    return inv.name.trim().length > 0 || inv.email.trim().length > 0 || inv.phone.trim().length > 0;
  }

  private parseAmount(raw: string): number {
    const parsed = parseFloat((raw ?? '').replace(/,/g, '').trim());
    return isNaN(parsed) || parsed < 0 ? 0 : parsed;
  }

  private resetForm(): void {
    this.amount = '';
    this.currency = 'ETB';
    this.title = '';
    this.description = '';
    this.itemType = 'product';
    this.itemTypeOther = '';
    this.lineItems = [{ label: '', quantity: 1, unitPrice: '' }];
    this.expiresAt = '';
    this.maxUses = '';
    this.invites = [{ name: '', email: '', phone: '' }];
  }

  private showToast(msg: string): void {
    this.toastMessage.set(msg);
    setTimeout(() => {
      if (this.toastMessage() === msg) {
        this.toastMessage.set(null);
      }
    }, 4500);
  }
}
