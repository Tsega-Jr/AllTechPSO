import { Component, OnInit, computed, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ProviderIntegrationDto } from '../../shared/models/provider';
import { ConfigurationChange } from './providers.service';
import { isAbsoluteUrl } from './provider-format';

export interface ConfigSubmit {
  change: ConfigurationChange;
  /** Present only when the change goes through approval. */
  reason: string | null;
}

/**
 * Edits the provider fields Payment's configuration API accepts: base URL and the
 * configured flag. Live providers need a reason because the change becomes an approval.
 */
@Component({
  selector: 'app-provider-config-dialog',
  standalone: true,
  imports: [FormsModule],
  template: `
    <div class="scrim" (click)="cancelled.emit()"></div>
    <div class="modal modal-sm" role="dialog" aria-modal="true" aria-labelledby="provider-config-title">
      <div class="modal-head">
        <h3 id="provider-config-title">Edit configuration</h3>
        <button class="icon-btn" type="button" (click)="cancelled.emit()" aria-label="Close">✕</button>
      </div>
      <p class="confirm-text">
        @if (needsApproval()) {
          {{ provider().displayName }} is {{ provider().status }}, so this change goes to approval
          (two approvers) and Payment applies it once approved.
        } @else {
          {{ provider().displayName }} is inactive, so this change is saved to Payment straight away.
        }
      </p>

      <div class="field" style="margin-top: 14px">
        <label for="provider-base-url">Base URL</label>
        <input id="provider-base-url" type="url" placeholder="https://api.provider.example — leave blank to keep the current value"
               [ngModel]="baseUrl()" (ngModelChange)="baseUrl.set($event)" />
        @if (urlError()) { <span class="field-error">{{ urlError() }}</span> }
      </div>

      <label class="check" style="margin-top: 12px">
        <input type="checkbox" [ngModel]="configured()" (ngModelChange)="configured.set($event)" />
        <span>
          <strong>Configured</strong>
          <small>Credentials and endpoints are in place and the provider can be activated.</small>
        </span>
      </label>

      @if (needsApproval()) {
        <div class="field" style="margin-top: 12px">
          <label for="provider-config-reason">Reason</label>
          <textarea id="provider-config-reason" rows="3" placeholder="At least 5 characters"
                    [ngModel]="reason()" (ngModelChange)="reason.set($event)"></textarea>
        </div>
      }

      <div class="modal-foot">
        <button class="btn btn-ghost btn-sm" type="button" (click)="cancelled.emit()" [disabled]="busy()">Cancel</button>
        <button class="btn btn-primary btn-sm" type="button" [disabled]="busy() || !valid()" (click)="submit()">
          {{ busy() ? 'Saving…' : (needsApproval() ? 'Submit for approval' : 'Save') }}
        </button>
      </div>
    </div>
  `
})
export class ProviderConfigDialog implements OnInit {
  readonly provider = input.required<ProviderIntegrationDto>();
  readonly needsApproval = input(false);
  readonly busy = input(false);

  readonly confirmed = output<ConfigSubmit>();
  readonly cancelled = output<void>();

  readonly baseUrl = signal('');
  readonly configured = signal(false);
  readonly reason = signal('');

  readonly urlError = computed(() => {
    const url = this.baseUrl().trim();
    return url && !isAbsoluteUrl(url) ? 'Enter an absolute http or https URL.' : null;
  });

  readonly changed = computed(() =>
    this.baseUrl().trim().length > 0 || this.configured() !== this.provider().isConfigured);

  readonly valid = computed(() =>
    this.changed() && !this.urlError() && (!this.needsApproval() || this.reason().trim().length >= 5));

  ngOnInit(): void {
    this.configured.set(this.provider().isConfigured);
  }

  submit(): void {
    if (!this.valid()) return;
    const url = this.baseUrl().trim();
    this.confirmed.emit({
      change: {
        baseUrl: url || null,
        isConfigured: this.configured() !== this.provider().isConfigured ? this.configured() : null
      },
      reason: this.needsApproval() ? this.reason().trim() : null
    });
  }
}
