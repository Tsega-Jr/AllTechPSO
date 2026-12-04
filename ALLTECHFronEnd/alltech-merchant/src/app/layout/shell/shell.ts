import { Component, OnInit, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';

import { Sidebar } from '../sidebar/sidebar';
import { Topbar } from '../topbar/topbar';
import { LayoutService } from '../layout.service';
import { SettlementStateService } from '../../core/services/settlement-state.service';
import { MerchantDashboardService } from '../../core/services/merchant-dashboard.service';

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, Sidebar, Topbar],
  templateUrl: './shell.html',
  styleUrl: './shell.scss'
})
export class Shell implements OnInit {
  protected readonly layout = inject(LayoutService);
  private readonly settlementState = inject(SettlementStateService);
  private readonly dashboardService = inject(MerchantDashboardService);

  ngOnInit(): void {
    // Preload merchant identity and settlement bank account synchronously into shared state
    this.dashboardService.resolveMerchantId().subscribe();
    this.settlementState.load().subscribe();
  }
}
