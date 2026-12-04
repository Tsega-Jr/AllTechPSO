import { Component, OnInit, inject, signal } from '@angular/core';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { ReconciliationItemDto, ReconciliationStatementDto } from '../../shared/models/payment';
import { RouterLink } from '@angular/router';
import { OwnerUnavailable } from '../../shared/components/owner-unavailable/owner-unavailable';

/** Payment reconciliation API (served by the Payment module; amounts are minor units). */
const RECON = 'payments/reconciliation';

/** Provider adapter codes Payment accepts on a statement. */
const PROVIDER_CODES = ['TELEBIRR', 'CBEBIRR', 'MPESA', 'AWASH', 'CYBERSOURCE'];

interface StatementLine {
  providerTransactionId: string;
  providerReference: string;
  providerAmount: number;
  providerFee: number;
  currency: string;
  providerTransactionDate: string;
}

@Component({
  selector: 'app-reconciliation',
  standalone: true,
  imports: [RouterLink, OwnerUnavailable],
  templateUrl: './reconciliation.html',
  styleUrl: './reconciliation.scss'
})
export class Reconciliation implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);

  readonly canResolve = this.auth.hasPermission('settlement.manage');
  readonly providerCodes = PROVIDER_CODES;
  readonly matchStatuses = ['matched', 'unmatched', 'disputed'];

  readonly ownerUnavailable = signal(false);
  readonly error = signal<string | null>(null);

  readonly statements = signal<ReconciliationStatementDto[]>([]);
  readonly statementsLoading = signal(false);
  readonly selected = signal<ReconciliationStatementDto | null>(null);

  readonly items = signal<ReconciliationItemDto[]>([]);
  readonly itemsLoading = signal(false);
  readonly matchFilter = signal('');

  readonly providerCode = signal(PROVIDER_CODES[0]);
  readonly fileName = signal('');
  readonly uploadBusy = signal(false);
  readonly matchBusy = signal(false);

  readonly detail = signal<ReconciliationItemDto | null>(null);
  readonly resolveNote = signal('');
  readonly resolveBusy = signal(false);

  ngOnInit(): void {
    this.loadStatements();
  }

  loadStatements(selectId?: string): void {
    this.statementsLoading.set(true);
    this.error.set(null);
    this.api.get<ReconciliationStatementDto[]>(`${RECON}/statements`, { limit: 50 }).subscribe({
      next: r => {
        const list = r.data ?? [];
        this.statements.set(list);
        this.statementsLoading.set(false);
        const keep = list.find(s => s.id === (selectId ?? this.selected()?.id));
        if (keep) this.select(keep);
      },
      error: e => { this.statementsLoading.set(false); this.handleLoadError(e); }
    });
  }

  select(s: ReconciliationStatementDto): void {
    this.selected.set(s);
    this.loadItems();
  }

  loadItems(): void {
    const s = this.selected();
    if (!s) return;
    this.itemsLoading.set(true);
    this.api.get<ReconciliationItemDto[]>(`${RECON}/statements/${s.id}/exceptions`, {
      matchStatus: this.matchFilter() || undefined
    }).subscribe({
      next: r => { this.items.set(r.data ?? []); this.itemsLoading.set(false); },
      error: e => { this.itemsLoading.set(false); this.handleLoadError(e); }
    });
  }

  onFile(ev: Event): void {
    const input = ev.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    this.fileName.set(file.name);
    if (file.name.toLowerCase().endsWith('.xlsx')) {
      this.toast.error('Upload a CSV export of the first sheet. XLSX is not parsed in Admin.');
      return;
    }
    file.text()
      .then(csv => this.upload(csv))
      .catch(() => this.toast.error('Could not read the file.'))
      .finally(() => { input.value = ''; });
  }

  private upload(csv: string): void {
    const lines = parseStatementCsv(csv);
    if (lines.length === 0) {
      this.toast.error('No statement rows found. Use CSV columns providerRef,amount,currency.');
      return;
    }
    const now = new Date();
    const periodStart = new Date(now.getFullYear(), now.getMonth(), now.getDate()).toISOString();
    this.uploadBusy.set(true);
    this.api.post<ReconciliationStatementDto>(`${RECON}/statements`, {
      providerCode: this.providerCode(),
      merchantId: null,
      statementDate: now.toISOString(),
      periodStart,
      periodEnd: now.toISOString(),
      currency: lines[0].currency,
      sourceReference: this.fileName() || 'admin-portal-upload',
      lineItems: lines
    }).subscribe({
      next: r => {
        this.uploadBusy.set(false);
        this.toast.success(`Uploaded ${r.data?.totalLineItems ?? lines.length} statement rows to Payment.`);
        this.loadStatements(r.data?.id);
      },
      error: e => { this.uploadBusy.set(false); this.toast.error(this.actionError(e)); }
    });
  }

  runMatch(): void {
    const s = this.selected();
    if (!s || this.matchBusy()) return;
    this.matchBusy.set(true);
    this.api.post<ReconciliationStatementDto>(`${RECON}/statements/${s.id}/match`, {}).subscribe({
      next: r => {
        this.matchBusy.set(false);
        const d = r.data;
        this.toast.success(d
          ? `Matching complete — ${d.matchedCount} matched, ${d.unmatchedCount} unmatched, ${d.disputedCount} disputed.`
          : 'Matching complete.');
        this.loadStatements(s.id);
      },
      error: e => { this.matchBusy.set(false); this.toast.error(this.actionError(e)); }
    });
  }

  openDetail(i: ReconciliationItemDto): void { this.detail.set(i); this.resolveNote.set(''); }
  closeDetail(): void { this.detail.set(null); }

  resolve(): void {
    const d = this.detail();
    if (!d || this.resolveBusy()) return;
    this.resolveBusy.set(true);
    this.api.patch<ReconciliationItemDto>(`${RECON}/exceptions/${d.id}`, {
      exceptionStatus: 'resolved',
      notes: this.resolveNote().trim() || 'Investigated'
    }).subscribe({
      next: () => {
        this.resolveBusy.set(false);
        this.closeDetail();
        this.toast.success('Exception marked resolved.');
        this.loadItems();
      },
      error: e => { this.resolveBusy.set(false); this.toast.error(this.actionError(e)); }
    });
  }

  isResolved(i: ReconciliationItemDto): boolean { return i.exceptionStatus === 'resolved'; }

  /** Payment amounts are in minor units (1 ETB = 100). */
  money(minor: number | null | undefined): string {
    if (minor == null) return '—';
    return (minor / 100).toLocaleString('en-US', { minimumFractionDigits: 2 });
  }

  fmtDate(v: string | null | undefined): string {
    if (!v) return '—';
    return new Date(v).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' });
  }

  valueOf(e: Event): string { return (e.target as HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement).value; }

  private handleLoadError(e: unknown): void {
    if (ApiService.isOwnerUnavailable(e)) this.ownerUnavailable.set(true);
    else this.error.set(ApiService.errorMessage(e));
  }

  private actionError(e: unknown): string {
    return ApiService.isOwnerUnavailable(e)
      ? 'The Payment module is not reachable right now. Try again later.'
      : ApiService.errorMessage(e);
  }
}

/** Parses `providerRef,amount,currency` rows (amount in ETB) into Payment line items (minor units). */
function parseStatementCsv(text: string): StatementLine[] {
  const now = new Date().toISOString();
  const lines: StatementLine[] = [];
  for (const raw of text.replace(/\r/g, '').split('\n')) {
    const row = raw.trim();
    if (!row || /^(providerRef|provider_ref|ref)\b/i.test(row)) continue;
    const [ref, amountText, currency] = row.split(',').map(p => p.trim());
    const amount = Number(amountText);
    if (!ref || !Number.isFinite(amount)) continue;
    lines.push({
      providerTransactionId: ref,
      providerReference: ref,
      providerAmount: Math.round(amount * 100),
      providerFee: 0,
      currency: currency || 'ETB',
      providerTransactionDate: now
    });
  }
  return lines;
}
