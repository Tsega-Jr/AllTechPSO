import { Component, inject } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { OwnerUnavailable } from '../../shared/components/owner-unavailable/owner-unavailable';

/** Route data for screens whose owner module has no API yet. */
export interface OwnerPendingData {
  feature: string;
  owner: string;
  needs?: string;
}

/**
 * Stands in for a whole screen until its owner module ships the API.
 * Configured per route through `data` (see app.routes.ts).
 */
@Component({
  selector: 'app-owner-pending',
  standalone: true,
  imports: [OwnerUnavailable],
  template: `
    <div class="page-head"><div><h1>{{ data.feature }}</h1></div></div>
    <app-owner-unavailable [feature]="data.feature" [owner]="data.owner" [needs]="data.needs ?? null" />
  `,
  styles: [`
    .page-head { margin-bottom: 28px; }
    .page-head h1 { margin: 0; font-size: 1.7rem; color: var(--xpay-navy); }
  `]
})
export class OwnerPending {
  readonly data = inject(ActivatedRoute).snapshot.data as OwnerPendingData;
}
