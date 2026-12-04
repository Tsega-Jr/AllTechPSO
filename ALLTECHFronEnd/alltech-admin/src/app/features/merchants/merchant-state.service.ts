import { Injectable, signal } from '@angular/core';

export interface MerchantFilterState {
  page: number;
  search: string;
  statusFilter: string;
  riskFilter: string;
  kybFilter: string;
}

@Injectable({
  providedIn: 'root'
})
export class MerchantStateService {
  readonly page = signal(1);
  readonly search = signal('');
  readonly statusFilter = signal('');
  readonly riskFilter = signal('');
  readonly kybFilter = signal('');

  setState(state: Partial<MerchantFilterState>): void {
    if (state.page !== undefined) this.page.set(state.page);
    if (state.search !== undefined) this.search.set(state.search);
    if (state.statusFilter !== undefined) this.statusFilter.set(state.statusFilter);
    if (state.riskFilter !== undefined) this.riskFilter.set(state.riskFilter);
    if (state.kybFilter !== undefined) this.kybFilter.set(state.kybFilter);
  }

  reset(): void {
    this.page.set(1);
    this.search.set('');
    this.statusFilter.set('');
    this.riskFilter.set('');
    this.kybFilter.set('');
  }

  getQueryParams(): Record<string, string | number> {
    const params: Record<string, string | number> = {};
    if (this.page() > 1) params['page'] = this.page();
    if (this.search()) params['search'] = this.search();
    if (this.statusFilter()) params['status'] = this.statusFilter();
    if (this.riskFilter()) params['risk'] = this.riskFilter();
    if (this.kybFilter()) params['kyb'] = this.kybFilter();
    return params;
  }
}
