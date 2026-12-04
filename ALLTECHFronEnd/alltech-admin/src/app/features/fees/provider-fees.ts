import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import Swal from 'sweetalert2';
import { ApiService } from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { ToastService } from '../../core/services/toast.service';
import { ApprovalDto } from '../../shared/models/approval';
import {
  CalculationType, ProviderFeeRuleDto, ProviderFeeScheduleDto, TransactionType, UpsertProviderFeeRuleRequest
} from '../../shared/models/fees';
import {
  CALCULATION_TYPES, PAYMENT_METHODS, PROVIDER_FEES, TRANSACTION_TYPES, bpsToPercent, etbToMinor, fmtDate, humanize,
  localInputToIso, minorToEtb, percentToBps, pillStatus, ruleSummary, shortId
} from './fee-format';

interface ProviderGroup { providerCode: string; schedules: ProviderFeeScheduleDto[]; }

@Component({
  selector: 'app-provider-fees',
  standalone: true,
  imports: [FormsModule, RouterLink],
  templateUrl: './provider-fees.html',
  styleUrl: './fees.scss'
})
export class ProviderFees implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);

  readonly canManage = PROVIDER_FEES.some(p => this.auth.hasPermission(p));

  readonly schedules = signal<ProviderFeeScheduleDto[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly busy = signal(false);

  readonly groups = computed<ProviderGroup[]>(() => {
    const map = new Map<string, ProviderFeeScheduleDto[]>();
    for (const s of this.schedules()) map.set(s.providerCode, [...(map.get(s.providerCode) ?? []), s]);
    return Array.from(map, ([providerCode, schedules]) => ({ providerCode, schedules }));
  });

  // New schedule
  readonly creating = signal(false);
  readonly newCode = signal('');
  readonly newName = signal('');
  readonly newCurrency = signal('ETB');
  readonly newNotes = signal('');

  // Selected schedule drawer
  readonly selected = signal<ProviderFeeScheduleDto | null>(null);
  readonly ruleForm = signal<RuleFormState | null>(null);
  readonly submitReason = signal('');
  readonly submitEffective = signal('');

  readonly transactionTypes = TRANSACTION_TYPES;
  readonly calculationTypes = CALCULATION_TYPES.filter(c => c.value !== 'tiered');
  readonly paymentMethods = PAYMENT_METHODS;
  readonly fmtDate = fmtDate;
  readonly humanize = humanize;
  readonly pillStatus = pillStatus;
  readonly ruleSummary = ruleSummary;
  readonly shortId = shortId;

  ngOnInit(): void { this.load(); }

  load(reselect?: string): void {
    this.api.get<ProviderFeeScheduleDto[]>('admin/fees/provider-schedules').subscribe({
      next: r => {
        this.schedules.set(r.data ?? []);
        this.loading.set(false);
        this.error.set(null);
        if (reselect) this.selected.set(this.schedules().find(s => s.id === reselect) ?? null);
      },
      error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); }
    });
  }

  hasOpenDraft(code: string): boolean {
    return this.schedules().some(s => s.providerCode === code && (s.status === 'draft' || s.status === 'pending_approval'));
  }

  // ── Schedules ──────────────────────────────────────────────────────────────

  openCreate(): void {
    this.newCode.set(''); this.newName.set(''); this.newCurrency.set('ETB'); this.newNotes.set('');
    this.creating.set(true);
  }

  create(): void {
    this.busy.set(true);
    this.api.post<ProviderFeeScheduleDto>('admin/fees/provider-schedules', {
      providerCode: this.newCode().trim(), name: this.newName().trim(),
      currency: this.newCurrency().trim().toUpperCase(), notes: this.newNotes().trim() || null
    }).subscribe({
      next: r => { this.busy.set(false); this.creating.set(false); this.toast.success('Draft schedule created. Add cost rules, then submit.'); this.load(r.data?.id); },
      error: e => { this.busy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  newVersion(s: ProviderFeeScheduleDto): void {
    this.busy.set(true);
    this.api.post<ProviderFeeScheduleDto>(`admin/fees/provider-schedules/${s.id}/new-version`, {}).subscribe({
      next: r => { this.busy.set(false); this.toast.success(`v${r.data?.versionNumber} draft created.`); this.load(r.data?.id); },
      error: e => { this.busy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  open(s: ProviderFeeScheduleDto): void {
    this.selected.set(s);
    this.ruleForm.set(null);
    this.submitReason.set('');
    this.submitEffective.set('');
  }

  submit(): void {
    const s = this.selected();
    if (!s) return;
    this.busy.set(true);
    this.api.post<ApprovalDto>(`admin/fees/provider-schedules/${s.id}/submit`, {
      reason: this.submitReason().trim(),
      effectiveFromUtc: localInputToIso(this.submitEffective()),
      rowVersion: s.rowVersion
    }).subscribe({
      next: r => {
        this.busy.set(false);
        this.toast.success('Submitted for approval. Current provider costs stand until it is approved.');
        if (r.data) this.router.navigate(['/approvals', r.data.id]);
      },
      error: e => { this.busy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  // ── Rules ──────────────────────────────────────────────────────────────────

  editRule(rule: ProviderFeeRuleDto | null): void {
    this.ruleForm.set({
      id: rule?.id ?? null,
      paymentMethod: rule?.paymentMethod ?? '',
      transactionType: rule?.transactionType ?? 'payment',
      calculationType: rule?.calculationType ?? 'percentage',
      percent: bpsToPercent(rule?.percentageBps),
      fixedEtb: minorToEtb(rule?.fixedAmountMinor),
      minEtb: minorToEtb(rule?.minFeeMinor),
      maxEtb: minorToEtb(rule?.maxFeeMinor)
    });
  }

  patchRule<K extends keyof RuleFormState>(key: K, value: RuleFormState[K]): void {
    this.ruleForm.update(f => (f ? { ...f, [key]: value } : f));
  }

  saveRule(): void {
    const s = this.selected();
    const f = this.ruleForm();
    if (!s || !f) return;
    const usesPct = f.calculationType !== 'fixed';
    const usesFixed = f.calculationType !== 'percentage';
    const body: UpsertProviderFeeRuleRequest = {
      paymentMethod: f.paymentMethod.trim() || null,
      transactionType: f.transactionType,
      calculationType: f.calculationType,
      percentageBps: usesPct ? percentToBps(f.percent) : null,
      fixedAmountMinor: usesFixed ? etbToMinor(f.fixedEtb) : null,
      minFeeMinor: etbToMinor(f.minEtb),
      maxFeeMinor: etbToMinor(f.maxEtb)
    };
    const call = f.id
      ? this.api.put(`admin/fees/provider-schedules/${s.id}/rules/${f.id}`, body)
      : this.api.post(`admin/fees/provider-schedules/${s.id}/rules`, body);
    this.busy.set(true);
    call.subscribe({
      next: () => { this.busy.set(false); this.ruleForm.set(null); this.toast.success('Cost rule saved.'); this.load(s.id); },
      error: e => { this.busy.set(false); this.toast.error(ApiService.errorMessage(e)); }
    });
  }

  async deleteRule(rule: ProviderFeeRuleDto): Promise<void> {
    const s = this.selected();
    if (!s) return;
    const ok = await Swal.fire({ title: 'Delete this cost rule?', icon: 'warning', showCancelButton: true, confirmButtonText: 'Delete' });
    if (!ok.isConfirmed) return;
    this.api.delete(`admin/fees/provider-schedules/${s.id}/rules/${rule.id}`).subscribe({
      next: () => { this.toast.success('Cost rule deleted.'); this.load(s.id); },
      error: e => this.toast.error(ApiService.errorMessage(e))
    });
  }
}

interface RuleFormState {
  id: string | null;
  paymentMethod: string;
  transactionType: TransactionType;
  calculationType: CalculationType;
  percent: number | null;
  fixedEtb: number | null;
  minEtb: number | null;
  maxEtb: number | null;
}
