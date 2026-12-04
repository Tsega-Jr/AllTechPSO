import { Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { ApiService } from '../../../core/services/api.service';
import { OwnerUnavailable } from '../../../shared/components/owner-unavailable/owner-unavailable';
import { AdminDisputeDto, AdminTimelineEventDto } from '../../../shared/models/payment';
import { FinanceBase } from '../finance-pages';
import { FinBadge } from '../finance-ui';

/** One dispute or investigation case and its history. Read-only. */
@Component({
  selector: 'app-finance-dispute-detail',
  standalone: true,
  imports: [RouterLink, FinBadge, OwnerUnavailable],
  templateUrl: './dispute-detail.html',
  styleUrl: '../finance.scss'
})
export class DisputeDetail extends FinanceBase implements OnInit {
  private readonly route = inject(ActivatedRoute);

  readonly dispute = signal<AdminDisputeDto | null>(null);
  readonly timeline = signal<AdminTimelineEventDto[] | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly unavailable = signal(false);

  ngOnInit(): void {
    const id = this.route.snapshot.paramMap.get('id') ?? '';
    this.finance.get<AdminDisputeDto>(`admin/disputes/${id}`).subscribe({
      next: r => {
        this.dispute.set(r.data);
        this.loading.set(false);
        if (!r.data) return;
        this.merchants.load([r.data.merchantId]).subscribe();
        this.finance.get<AdminTimelineEventDto[]>(`admin/disputes/${id}/timeline`).subscribe({
          next: t => this.timeline.set(t.data ?? []),
          error: () => this.timeline.set([])
        });
      },
      error: e => {
        this.loading.set(false);
        if (ApiService.isOwnerUnavailable(e)) this.unavailable.set(true);
        else this.error.set(ApiService.errorMessage(e));
      }
    });
  }

  overdue(d: AdminDisputeDto): boolean {
    return !!d.deadlineUtc && !d.resolvedAtUtc && new Date(d.deadlineUtc).getTime() < Date.now();
  }

  copy(value: string | null | undefined): void {
    if (!value) return;
    navigator.clipboard?.writeText(value).then(() => this.toast.show('Copied to clipboard.', 'info'));
  }
}
