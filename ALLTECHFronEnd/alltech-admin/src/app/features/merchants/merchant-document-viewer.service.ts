import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';

import { ApiService } from '../../core/services/api.service';
import { ToastService } from '../../core/services/toast.service';
import { AdminDocumentAccessLinkDto, AdminMerchantDocumentDto } from '../../shared/models/admin';

const API = 'admin/merchants';

/** File types every modern browser can show in a tab. */
const EXTENSION_TYPES: Record<string, string> = {
  pdf: 'application/pdf',
  png: 'image/png',
  jpg: 'image/jpeg',
  jpeg: 'image/jpeg',
  gif: 'image/gif',
  webp: 'image/webp',
  txt: 'text/plain'
};

/** How long the in-memory copy of the file stays reachable from the opened tab. */
const REVOKE_AFTER_MS = 60_000;

/**
 * Opens a merchant KYB document in a new tab.
 *
 * Merchant.Api serves the file as an attachment, so pointing a tab at its URL always
 * downloads it. Here the file is fetched as a blob and shown from a local object URL, which
 * lets the browser render PDFs and images, and lets errors become a readable message
 * instead of raw JSON in a new tab.
 */
@Injectable({ providedIn: 'root' })
export class MerchantDocumentViewer {
  private readonly api   = inject(ApiService);
  private readonly http  = inject(HttpClient);
  private readonly toast = inject(ToastService);

  /** Call straight from the click handler so the browser allows the new tab. */
  open(merchantId: string, doc: AdminMerchantDocumentDto, onDone: () => void): void {
    const tab = this.openPlaceholderTab(doc);
    void this.load(merchantId, doc, tab).finally(onDone);
  }

  private async load(merchantId: string, doc: AdminMerchantDocumentDto, tab: Window | null): Promise<void> {
    let link: AdminDocumentAccessLinkDto | null;
    try {
      const res = await firstValueFrom(
        this.api.post<AdminDocumentAccessLinkDto>(`${API}/${merchantId}/documents/${doc.id}/access-links`, {}));
      link = res.data;
    } catch {
      // The interceptor already shows a toast for a failed POST.
      tab?.close();
      return;
    }

    const url = toRelative(link?.url ?? '');
    if (!url) {
      tab?.close();
      this.toast.error('The server did not return a link for this document. Please try again.');
      return;
    }

    try {
      const res = await firstValueFrom(this.http.get(url, { responseType: 'blob', observe: 'response' }));
      const body = res.body;
      if (!body || body.size === 0) {
        tab?.close();
        this.toast.error('This document is empty and cannot be opened.');
        return;
      }

      const type = resolveType(res.headers.get('Content-Type'), doc);
      const objectUrl = URL.createObjectURL(new Blob([body], { type }));
      setTimeout(() => URL.revokeObjectURL(objectUrl), REVOKE_AFTER_MS);

      if (canPreview(type) && tab && !tab.closed) {
        tab.location.href = objectUrl;
        return;
      }

      tab?.close();
      if (canPreview(type)) {
        // The new tab was blocked; open the file here instead of losing it.
        window.open(objectUrl, '_blank', 'noopener');
        return;
      }
      download(objectUrl, doc.fileName || `document-${doc.id}`);
      this.toast.info("This file type can't be previewed in the browser, so it was downloaded.");
    } catch (err) {
      tab?.close();
      this.toast.error(await describeError(err));
    }
  }

  private openPlaceholderTab(doc: AdminMerchantDocumentDto): Window | null {
    const tab = window.open('', '_blank');
    if (!tab) return null;
    try {
      tab.opener = null;
      tab.document.title = doc.fileName || doc.documentTitle || 'Document';
      tab.document.body.style.cssText = 'font-family: system-ui, sans-serif; color: #555; padding: 32px;';
      tab.document.body.textContent = 'Loading document…';
    } catch {
      // Cosmetic only.
    }
    return tab;
  }
}

/** Access links come back relative; strip the origin if one is ever included. */
function toRelative(raw: string): string {
  if (!raw) return '';
  if (!/^https?:\/\//i.test(raw)) return raw;
  try {
    const u = new URL(raw);
    return u.pathname + u.search;
  } catch {
    return '';
  }
}

function resolveType(header: string | null, doc: AdminMerchantDocumentDto): string {
  const clean = (v: string | null | undefined) => (v ?? '').split(';')[0].trim().toLowerCase();
  const generic = (v: string) => !v || v === 'application/octet-stream' || v === 'binary/octet-stream';

  const fromHeader = clean(header);
  if (!generic(fromHeader)) return fromHeader;
  const fromDoc = clean(doc.mimeType);
  if (!generic(fromDoc)) return fromDoc;
  const ext = (doc.fileName ?? '').split('.').pop()?.toLowerCase() ?? '';
  return EXTENSION_TYPES[ext] ?? 'application/octet-stream';
}

function canPreview(type: string): boolean {
  return type === 'application/pdf' || type.startsWith('image/') || type === 'text/plain';
}

function download(objectUrl: string, fileName: string): void {
  const a = document.createElement('a');
  a.href = objectUrl;
  a.download = fileName;
  document.body.appendChild(a);
  a.click();
  a.remove();
}

/** Reads the blob error body (it is JSON from the server) and turns it into a message. */
async function describeError(err: unknown): Promise<string> {
  if (!(err instanceof HttpErrorResponse)) return 'The document could not be opened.';
  if (err.status === 0) return "Can't reach the server. Check your connection and try again.";

  let body: unknown = err.error;
  if (body instanceof Blob) {
    try { body = await body.text(); } catch { body = null; }
  }

  let code = '';
  if (typeof body === 'string' && body.trim()) {
    try {
      const parsed = JSON.parse(body) as { code?: unknown; error?: { code?: unknown } };
      const raw = parsed?.code ?? parsed?.error?.code;
      code = typeof raw === 'string' ? raw : '';
    } catch { /* not JSON */ }
  }

  if (code === 'document.not_found' || code === 'document.file_missing')
    return "This document's file could not be found. Ask the merchant to upload it again.";
  if (code.startsWith('access_link.'))
    return 'The secure link expired. Please try opening the document again.';
  if (err.status === 404 && !body)
    return 'The document service is not available right now. Please try again later.';
  if (err.status === 404)
    return "This document's file could not be found. Ask the merchant to upload it again.";

  return ApiService.errorMessage(new HttpErrorResponse({
    error: body, status: err.status, statusText: err.statusText, url: err.url ?? undefined
  }));
}
