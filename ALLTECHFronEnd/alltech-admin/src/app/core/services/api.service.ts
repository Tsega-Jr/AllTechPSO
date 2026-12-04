import { Injectable, inject } from '@angular/core';
import { HttpErrorResponse, HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';

import { ApiResponse } from '../../shared/models/api-response';
import { ApiProblem } from '../../shared/models/identity';

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/api/v1';

  ping(): Observable<ApiResponse<{ service: string; version: string; status: string; database: string; timestampUtc: string }>> {
    return this.http.get<ApiResponse<{ service: string; version: string; status: string; database: string; timestampUtc: string }>>(`${this.baseUrl}/ping`);
  }

  list<T>(path: string, params?: Record<string, string | number | boolean>): Observable<ApiResponse<T[]>> {
    let httpParams = new HttpParams();
    if (params) {
      for (const [key, value] of Object.entries(params)) {
        httpParams = httpParams.set(key, String(value));
      }
    }
    return this.http.get<ApiResponse<T[]>>(`${this.baseUrl}/${path}`, { params: httpParams });
  }

  get<T>(path: string, params?: Record<string, string | number | boolean | undefined>): Observable<ApiResponse<T>> {
    let httpParams = new HttpParams();
    if (params) {
      for (const [key, value] of Object.entries(params)) {
        if (value !== undefined && value !== null && value !== '') {
          httpParams = httpParams.set(key, String(value));
        }
      }
    }
    return this.http.get<ApiResponse<T>>(`${this.baseUrl}/${path}`, { params: httpParams });
  }

  getBlob(path: string, params?: Record<string, string | number | boolean | undefined>): Observable<Blob> {
    let httpParams = new HttpParams();
    if (params) {
      for (const [key, value] of Object.entries(params)) {
        if (value !== undefined && value !== null && value !== '') {
          httpParams = httpParams.set(key, String(value));
        }
      }
    }
    return this.http.get(`${this.baseUrl}/${path}`, { params: httpParams, responseType: 'blob' });
  }

  post<T>(path: string, body: unknown): Observable<ApiResponse<T>> {
    return this.http.post<ApiResponse<T>>(`${this.baseUrl}/${path}`, body);
  }

  put<T>(path: string, body: unknown): Observable<ApiResponse<T>> {
    return this.http.put<ApiResponse<T>>(`${this.baseUrl}/${path}`, body);
  }

  patch<T>(path: string, body: unknown): Observable<ApiResponse<T>> {
    return this.http.patch<ApiResponse<T>>(`${this.baseUrl}/${path}`, body);
  }

  delete(path: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${path}`);
  }

  /**
   * True when the owning module can't serve the call: unreachable (0), a stub route (501),
   * down (502-504), or a route it doesn't have (404 without an error body).
   * Screens show the "not available yet" notice instead of a generic error.
   */
  static isOwnerUnavailable(error: unknown): boolean {
    if (!(error instanceof HttpErrorResponse)) return false;
    if ([0, 501, 502, 503, 504].includes(error.status)) return true;
    return error.status === 404 && !error.error;
  }

  /** Best-effort human-readable message from an API error response. */
  static errorMessage(error: unknown): string {
    if (error instanceof HttpErrorResponse) {
      // Server faults (5xx) carry internal details (config keys, stack text) that mean nothing to
      // staff and shouldn't be shown. Keep the raw error in the console for developers only.
      if (error.status >= 500) {
        console.error(`API ${error.status} from ${error.url ?? 'unknown URL'}`, error.error);
        return ApiService.serverErrorMessage(error.status);
      }

      // 0. Handle raw text response that might be a JSON string
      let body: any = error.error;
      if (typeof body === 'string' && body.trim().length > 0) {
        try {
          body = JSON.parse(body);
        } catch {
          if (!body.trim().startsWith('<')) {
            return body.trim();
          }
        }
      }

      if (body && typeof body === 'object') {
        // 1. Check validation errors dictionary (ASP.NET Core ValidationProblemDetails / FluentValidation)
        if (body.errors && typeof body.errors === 'object') {
          const messages: string[] = [];
          for (const val of Object.values(body.errors)) {
            if (Array.isArray(val)) {
              messages.push(...val.filter((v): v is string => typeof v === 'string' && v.trim().length > 0));
            } else if (typeof val === 'string' && val.trim().length > 0) {
              messages.push(val.trim());
            }
          }
          if (messages.length > 0) {
            return messages.join(' ');
          }
        }

        // 2. Check ApiResponse envelope: body.error?.message or body.error?.code
        if (body.error && typeof body.error === 'object') {
          if (typeof body.error.message === 'string' && body.error.message.trim().length > 0) {
            return body.error.message.trim();
          }
          if (typeof body.error.code === 'string' && body.error.code.trim().length > 0) {
            return body.error.code.trim();
          }
        }

        // 3. Check problem.detail
        if (typeof body.detail === 'string' && body.detail.trim().length > 0) {
          return body.detail.trim();
        }

        // 4. Check problem.message
        if (typeof body.message === 'string' && body.message.trim().length > 0) {
          return body.message.trim();
        }

        // 5. Check problem.title (if not generic validation title)
        if (typeof body.title === 'string' && body.title.trim().length > 0 && body.title !== 'One or more validation errors occurred.') {
          return body.title.trim();
        }

        // 6. Check problem.code
        if (typeof body.code === 'string' && body.code.trim().length > 0) {
          return body.code.trim();
        }
      }

      if (error.status === 0) {
        return 'Cannot reach the ALL-Tech Payment API. Is the backend running?';
      }
      if (error.status === 401 || error.status === 403) {
        return 'You do not have permission to perform this action.';
      }
      return ApiService.clientErrorMessage(error.status);
    }
    return 'An unexpected error occurred.';
  }

  /** Plain-language message for a 5xx; never includes the status code or server text. */
  private static serverErrorMessage(status: number): string {
    if (status === 502 || status === 503 || status === 504) {
      return 'This service is temporarily unavailable. Please try again in a few minutes.';
    }
    return 'Something went wrong on our side. Please try again, and contact support if it keeps happening.';
  }

  /** Fallback for a 4xx that came back without a readable message. */
  private static clientErrorMessage(status: number): string {
    switch (status) {
      case 400: return 'The request could not be processed. Check the details and try again.';
      case 404: return 'The requested item could not be found.';
      case 409: return 'This item was changed by someone else. Refresh and try again.';
      case 422: return 'Some of the details are not valid. Check them and try again.';
      case 429: return 'Too many requests. Please wait a moment and try again.';
      default: return 'The request could not be completed. Please try again.';
    }
  }
}