import { Injectable, inject, signal } from '@angular/core';
import { Observable, catchError, from, map, mergeMap, of, tap, toArray } from 'rxjs';
import { AdminMerchantProfileDto } from '../../shared/models/admin';
import { ApiService } from './api.service';

/**
 * Resolves merchant ids to display names for pages whose owner API only returns ids
 * (Payment's transactions, refunds, settlements, payouts). Names are cached for the session.
 */
@Injectable({ providedIn: 'root' })
export class MerchantNameCache {
  private readonly api = inject(ApiService);

  readonly names = signal<Record<string, string>>({});

  name(id: string | null | undefined): string {
    if (!id) return '—';
    return this.names()[id] ?? id.slice(0, 8);
  }

  remember(id: string, name: string): void {
    this.names.update(current => ({ ...current, [id]: name }));
  }

  /** Fetches the names not cached yet; emits how many could not be resolved. */
  load(ids: (string | null | undefined)[]): Observable<number> {
    const missing = [...new Set(ids.filter((id): id is string => !!id))].filter(id => !this.names()[id]);
    if (!missing.length) return of(0);

    return from(missing).pipe(
      mergeMap(id => this.api.get<AdminMerchantProfileDto>(`admin/merchants/${id}`).pipe(
        map(response => ({ id, name: response.data?.legalName || response.data?.name || null })),
        catchError(() => of({ id, name: null as string | null }))
      ), 5),
      toArray(),
      tap(results => {
        const resolved: Record<string, string> = {};
        for (const r of results) if (r.name) resolved[r.id] = r.name;
        this.names.update(current => ({ ...current, ...resolved }));
      }),
      map(results => results.filter(r => !r.name).length)
    );
  }
}
