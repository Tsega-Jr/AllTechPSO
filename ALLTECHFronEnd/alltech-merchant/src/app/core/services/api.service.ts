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

  post<T>(path: string, body: unknown, headers?: Record<string, string>): Observable<ApiResponse<T>> {
    return this.http.post<ApiResponse<T>>(`${this.baseUrl}/${path}`, body, headers ? { headers } : {});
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

  /** Best-effort human-readable message from an API error response. */
  static errorMessage(error: unknown): string {
    if (error instanceof HttpErrorResponse) {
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
        // e.g. { errors: { Email: ["The Email field is not a valid e-mail address."] } }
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
      return `Request failed (${error.status}).`;
    }
    if (error instanceof Error) {
      return error.message;
    }
    return 'An unexpected error occurred.';
  }
}