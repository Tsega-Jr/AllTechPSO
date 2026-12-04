import { Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Step, Tone, humanize, toneFor } from './finance-format';
import type { PagedQuery } from './finance-pages';

/** Status badge with the prototype's tone colours. */
@Component({
  selector: 'app-fin-badge',
  standalone: true,
  template: `<span class="badge" [attr.data-tone]="resolvedTone()">{{ text() }}</span>`,
  styles: [`
    .badge { display: inline-flex; align-items: center; border-radius: 99px; padding: 2px 8px; font-size: 11px; font-weight: 700;
      letter-spacing: 0.02em; white-space: nowrap; background: #e8f3fb; color: #082054; }
    .badge[data-tone='good'] { background: #e7f6ef; color: #157a56; }
    .badge[data-tone='warn'] { background: #fff4df; color: #9a6416; }
    .badge[data-tone='bad'] { background: #fdecec; color: #b42318; }
    .badge[data-tone='muted'] { background: #eef2f5; color: #61737f; }
  `]
})
export class FinBadge {
  readonly label = input.required<string | null | undefined>();
  /** Overrides the tone derived from the label. */
  readonly tone = input<Tone | null>(null);
  /** Show the label as given instead of humanizing it. */
  readonly raw = input(false);

  readonly text = computed(() => this.raw() ? (this.label() ?? '—') : humanize(this.label()));
  readonly resolvedTone = computed(() => this.tone() ?? toneFor(this.label()));
}

/** Approval progress strip (request → approval → dispatch → owner → executed). */
@Component({
  selector: 'app-fin-stepper',
  standalone: true,
  imports: [RouterLink],
  template: `
    <div class="stepper">
      @for (step of steps(); track step.label) {
        <div class="step" [attr.data-state]="step.state"><b>{{ step.label }}</b><small>{{ step.detail }}</small></div>
      }
    </div>
    @if (approvalId()) {
      <a class="stepper-link" [routerLink]="['/approvals', approvalId()]">Open the approval request →</a>
    }
  `,
  styles: [`
    :host { display: block; margin: 0 0 14px; }
    .stepper { display: flex; overflow-x: auto; border-radius: 10px; border: 1px solid #e4edf3; background: #fff; }
    .step { flex: 1; min-width: 130px; padding: 8px 10px; border-top: 3px solid #d7e2ea; border-right: 1px solid #eef3f7; }
    .step:last-child { border-right: 0; }
    .step[data-state='done'] { border-top-color: #1d9b6e; }
    .step[data-state='current'] { border-top-color: #009FB5; }
    .step[data-state='failed'] { border-top-color: #d9534f; }
    .step b { display: block; font-size: 12px; color: var(--xpay-navy); }
    .step small { display: block; margin-top: 2px; color: #61737f; font-size: 11.5px; word-break: break-word; }
    .stepper-link { display: inline-block; margin-top: 6px; font-size: 12.5px; font-weight: 600; color: var(--xpay-dark-blue); }
  `]
})
export class FinStepper {
  readonly steps = input.required<Step[]>();
  readonly approvalId = input<string | null>(null);
}

/** Pager for a PagedQuery. */
@Component({
  selector: 'app-fin-pager',
  standalone: true,
  template: `
    <div class="pager">
      <span>{{ query().totalCount() }} records · page {{ query().page() }} of {{ query().totalPages() }}</span>
      <button class="btn btn-ghost btn-xs" type="button" [disabled]="query().page() <= 1 || query().loading()" (click)="query().goto(query().page() - 1)">Previous</button>
      <button class="btn btn-ghost btn-xs" type="button" [disabled]="query().page() >= query().totalPages() || query().loading()" (click)="query().goto(query().page() + 1)">Next</button>
    </div>
  `
})
export class FinPager {
  // eslint-disable-next-line @typescript-eslint/no-explicit-any -- any row type
  readonly query = input.required<PagedQuery<any>>();
}
