import { Component, computed, input } from '@angular/core';

/**
 * Shown wherever a feature depends on an API the owning module (Payment, Merchant…)
 * has not released yet. Admin never substitutes demo data for a missing owner API.
 */
@Component({
  selector: 'app-owner-unavailable',
  standalone: true,
  templateUrl: './owner-unavailable.html',
  styleUrl: './owner-unavailable.scss'
})
export class OwnerUnavailable {
  /** What the staff member was trying to see, e.g. "Refunds". */
  readonly feature = input.required<string>();
  /** Module that owns the data. Empty when no module owns it yet. */
  readonly owner = input<string>('Payment');
  /** Optional description of the missing API, e.g. "a platform-wide refund list". */
  readonly needs = input<string | null>(null);
  /** Compact variant for use inside a tab or panel instead of a whole page. */
  readonly compact = input(false);

  readonly ownerLabel = computed(() => this.owner() ? `the ${this.owner()} module` : 'a module that has not been built yet');
}
