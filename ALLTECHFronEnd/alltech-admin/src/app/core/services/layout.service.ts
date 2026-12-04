import { Injectable, signal } from '@angular/core';

@Injectable({
  providedIn: 'root'
})
export class LayoutService {
  /** Tracks whether the main sidebar is collapsed / hidden */
  readonly sidebarHidden = signal(false);

  toggleSidebar(): void {
    this.sidebarHidden.update(v => !v);
  }

  setSidebarHidden(hidden: boolean): void {
    this.sidebarHidden.set(hidden);
  }
}
