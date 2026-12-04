import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ApiService } from '../../core/services/api.service';
import { WorkflowDto } from '../../shared/models/approval';
import { modeLabel } from './approval-format';

/** The stages each request type passes through, derived live from its approval policy. */
@Component({
  selector: 'app-workflow-management',
  standalone: true,
  imports: [FormsModule, RouterLink],
  template: `
    <div class="page-head">
      <div>
        <div class="breadcrumb"><span>Approvals &amp; Workflows</span><span>›</span><span>Workflow Management</span></div>
        <h1>Workflow management</h1>
        <p>The stages a request passes through, with the permission or service that owns each stage.
           Stages come from the approval policy, so editing a policy changes its workflow.</p>
      </div>
    </div>

    <div class="toolbar">
      <label class="search-box">
        <input type="search" placeholder="Search workflows" [ngModel]="search()" (ngModelChange)="search.set($event)" />
      </label>
      <label class="filter-group">
        <span>Execution</span>
        <select [ngModel]="mode()" (ngModelChange)="mode.set($event)">
          <option value="">All routes</option>
          <option value="admin_local">Applied in Admin</option>
          <option value="owner_dispatch">Outbox dispatch</option>
          <option value="owner_sync">Direct owner call</option>
        </select>
      </label>
    </div>

    @if (error()) { <div class="alert-box">{{ error() }}</div> }
    @if (loading()) { <div class="loading-row"><span class="spinner"></span> Loading workflows…</div> }

    @for (flow of filtered(); track flow.actionType) {
      <section class="panel">
        <div class="panel-body">
          <div class="flow-head">
            <h3>{{ flow.name }}</h3>
            <span class="panel-note">
              <span class="mono">{{ flow.actionType }}</span> · {{ flow.module }} · {{ modeLabel(flow.executionMode) }}
              @if (!flow.isActive) { · <span class="status-pill" data-status="Cancelled">policy inactive</span> }
              · <a class="link" [routerLink]="['/approvals/policies', flow.actionType]">Policy</a>
            </span>
          </div>
          <div class="flow">
            @for (step of flow.steps; track step.name; let last = $last) {
              <div class="flow-node" [class.execution]="step.kind === 'execution'">
                <strong>{{ step.name }}</strong>
                <span class="owner">{{ step.owner }}</span>
                <p>{{ step.condition }}</p>
              </div>
              @if (!last) { <div class="flow-arrow" aria-hidden="true">→</div> }
            }
          </div>
        </div>
      </section>
    } @empty {
      @if (!loading()) { <div class="empty-inline">No workflows match.</div> }
    }
  `,
  styleUrl: './approvals.scss'
})
export class WorkflowManagement implements OnInit {
  private readonly api = inject(ApiService);

  readonly flows = signal<WorkflowDto[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly search = signal('');
  readonly mode = signal('');

  readonly filtered = computed(() => {
    const s = this.search().trim().toLowerCase();
    const m = this.mode();
    return this.flows().filter(f =>
      (!m || f.executionMode === m) &&
      (!s || f.name.toLowerCase().includes(s) || f.actionType.includes(s) || f.module.includes(s)));
  });

  readonly modeLabel = modeLabel;

  ngOnInit(): void {
    this.api.get<WorkflowDto[]>('admin/approvals/workflows').subscribe({
      next: r => { this.flows.set(r.data ?? []); this.loading.set(false); },
      error: e => { this.error.set(ApiService.errorMessage(e)); this.loading.set(false); }
    });
  }
}
