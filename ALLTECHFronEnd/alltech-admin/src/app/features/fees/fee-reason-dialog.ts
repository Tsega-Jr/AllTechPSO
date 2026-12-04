import { Component, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

/** Small modal that collects a mandatory reason (≥ 5 chars) before a lifecycle action. */
@Component({
  selector: 'app-fee-reason-dialog',
  standalone: true,
  imports: [FormsModule],
  template: `
    <div class="scrim" (click)="cancelled.emit()"></div>
    <div class="modal modal-sm" role="dialog" aria-modal="true">
      <div class="modal-head">
        <h3>{{ title() }}</h3>
        <button class="icon-btn" type="button" (click)="cancelled.emit()" aria-label="Close">✕</button>
      </div>
      @if (message()) { <p class="confirm-text">{{ message() }}</p> }
      <div class="field" style="margin-top: 14px">
        <label for="fee-reason">Reason</label>
        <textarea id="fee-reason" rows="3" placeholder="At least 5 characters" [ngModel]="reason()" (ngModelChange)="reason.set($event)"></textarea>
      </div>
      <div class="modal-foot">
        <button class="btn btn-ghost btn-sm" type="button" (click)="cancelled.emit()" [disabled]="busy()">Cancel</button>
        <button class="btn btn-sm" type="button" [class.btn-danger]="tone() === 'danger'" [class.btn-primary]="tone() !== 'danger'"
                [disabled]="busy() || reason().trim().length < 5" (click)="confirmed.emit(reason().trim())">
          {{ busy() ? 'Saving…' : confirmLabel() }}
        </button>
      </div>
    </div>
  `
})
export class FeeReasonDialog {
  readonly title = input.required<string>();
  readonly message = input<string | null>(null);
  readonly confirmLabel = input('Confirm');
  readonly tone = input<'primary' | 'danger'>('primary');
  readonly busy = input(false);

  readonly confirmed = output<string>();
  readonly cancelled = output<void>();

  readonly reason = signal('');
}
