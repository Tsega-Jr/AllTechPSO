import { HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { PermissionDto } from '../../shared/models/identity';
import { ApiService } from './api.service';

export type CatalogState = 'idle' | 'loading' | 'ok' | 'forbidden' | 'error';

export interface PermissionModule {
  module: string;
  permissions: PermissionDto[];
}

/**
 * Identity's permission catalog (GET permissions, needs permissions.view), loaded once per
 * session. Used by the Roles dialog and the Approval Policy editor so both show the same
 * descriptions and only offer codes that can actually be granted.
 */
@Injectable({ providedIn: 'root' })
export class PermissionCatalog {
  private readonly api = inject(ApiService);

  readonly state = signal<CatalogState>('idle');
  readonly error = signal<string | null>(null);
  readonly permissions = signal<PermissionDto[]>([]);

  readonly groups = computed<PermissionModule[]>(() => {
    const byModule = new Map<string, PermissionDto[]>();
    for (const p of this.permissions()) {
      const list = byModule.get(p.module) ?? [];
      list.push(p);
      byModule.set(p.module, list);
    }
    return [...byModule.entries()]
      .sort(([a], [b]) => a.localeCompare(b))
      .map(([module, permissions]) => ({ module, permissions: [...permissions].sort((x, y) => x.code.localeCompare(y.code)) }));
  });

  private readonly byCodeMap = computed(() => {
    const map = new Map<string, PermissionDto>();
    for (const p of this.permissions()) map.set(p.code.toLowerCase(), p);
    return map;
  });

  /** Loads once; later calls reuse the result unless the last attempt failed. */
  load(): void {
    if (this.state() === 'loading' || this.state() === 'ok') return;
    this.state.set('loading');
    this.error.set(null);
    this.api.get<PermissionDto[]>('permissions').subscribe({
      next: r => {
        this.permissions.set(r.data ?? []);
        this.state.set('ok');
      },
      error: (e: unknown) => {
        const forbidden = e instanceof HttpErrorResponse && e.status === 403;
        this.state.set(forbidden ? 'forbidden' : 'error');
        this.error.set(forbidden ? null : ApiService.errorMessage(e));
      }
    });
  }

  retry(): void {
    if (this.state() === 'loading') return;
    this.state.set('idle');
    this.load();
  }

  byCode(code: string | null | undefined): PermissionDto | undefined {
    return code ? this.byCodeMap().get(code.trim().toLowerCase()) : undefined;
  }

  /** True only when the catalog is loaded and contains the code. */
  has(code: string | null | undefined): boolean {
    return !!this.byCode(code);
  }

  /** The permission's description, or the code itself when it is unknown or not loaded. */
  label(code: string | null | undefined): string {
    if (!code) return '—';
    return this.byCode(code)?.description || code;
  }
}
