import { Component, computed, effect, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';

import { ApiService } from '../../../core/services/api.service';
import { AuthService } from '../../../core/services/auth.service';
import { ModeService } from '../../../core/services/mode.service';
import {
  CreateMerchantWebhookRequest,
  MerchantWebhookEndpointDto,
  UpdateMerchantWebhookRequest,
  ToggleWebhookEndpointStatusRequest,
  WebhookTestPingResponse,
  WebhookEventInfo,
  MerchantWebhookDeliveryDto,
  WebhookDeliveryAttemptDto
} from '../../../shared/models/merchant';

export interface WebhookConfirmDialog {
  title: string;
  subtitle?: string;
  message: string;
  targetUrl?: string;
  confirmLabel: string;
  confirmType: 'danger' | 'warning' | 'primary' | 'gold';
  icon: 'warning' | 'danger' | 'refresh' | 'pause' | 'play' | 'trash';
  confirmAction: () => void;
}

export interface WebhookEventDefinition {
  id: string;
  label: string;
  code: string;
  category: 'Payment' | 'Refund' | 'Settlement';
  desc: string;
  samplePayload?: Record<string, unknown>;
}

@Component({
  selector: 'app-webhooks',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink],
  templateUrl: './webhooks.html',
  styles: [`
    /* ==========================================================================
       Webhooks Section Theme & Polish
       ========================================================================== */

    .webhook-env-tag {
      font-size: 0.72rem;
      font-weight: 700;
      letter-spacing: 0.08em;
      padding: 4px 10px;
      border-radius: 9999px;
      text-transform: uppercase;
      margin-left: 10px;
      vertical-align: middle;
      display: inline-flex;
      align-items: center;
      gap: 5px;
    }
    .webhook-env-test {
      background: rgba(245, 158, 11, 0.12);
      color: #b45309;
      border: 1px solid rgba(245, 158, 11, 0.35);
    }
    .webhook-env-live {
      background: rgba(16, 185, 129, 0.12);
      color: #047857;
      border: 1px solid rgba(16, 185, 129, 0.35);
    }

    /* Secret Reveal Box */
    .secret-box {
      font-family: var(--font-mono, "JetBrains Mono", Consolas, monospace);
      font-size: 0.85rem;
      background: #0f172a;
      color: #38bdf8;
      padding: 10px 14px;
      border-radius: 8px;
      border: 1px solid #334155;
      word-break: break-all;
      user-select: all;
      display: flex;
      align-items: center;
      gap: 8px;
    }

    /* Event Badges */
    .event-badge {
      font-size: 0.72rem;
      font-weight: 600;
      padding: 3px 8px;
      border-radius: 6px;
      display: inline-flex;
      align-items: center;
      gap: 4px;
      font-family: var(--font-mono, "JetBrains Mono", Consolas, monospace);
      transition: all 0.15s ease;
    }
    .event-badge-payment {
      background: #e0f2fe;
      color: #0369a1;
      border: 1px solid #bae6fd;
    }
    .event-badge-refund {
      background: #fef3c7;
      color: #92400e;
      border: 1px solid #fde68a;
    }
    .event-badge-settlement {
      background: #dcfce7;
      color: #166534;
      border: 1px solid #bbf7d0;
    }
    .event-badge-other {
      background: #f1f5f9;
      color: #475569;
      border: 1px solid #e2e8f0;
    }

    /* ==========================================================================
       Subscribed Event Types Interactive Selection Section
       ========================================================================== */

    .event-selection-box {
      background: #ffffff;
      border: 1.5px solid var(--xpay-border);
      border-radius: 12px;
      padding: 14px;
      box-shadow: 0 1px 3px rgba(8, 32, 84, 0.03);
      transition: border-color 0.15s ease;
    }
    .event-selection-box:focus-within {
      border-color: var(--xpay-bright-blue);
    }

    .event-selection-topbar {
      display: flex;
      align-items: center;
      justify-content: space-between;
      flex-wrap: wrap;
      gap: 8px;
      padding-bottom: 10px;
      margin-bottom: 12px;
      border-bottom: 1px solid #f1f5f9;
    }

    .event-counter-badge {
      font-size: 0.74rem;
      font-weight: 700;
      padding: 2px 8px;
      border-radius: 9999px;
      background: #e0f2fe;
      color: #0369a1;
      display: inline-flex;
      align-items: center;
      gap: 4px;
    }

    .event-filter-actions {
      display: flex;
      align-items: center;
      gap: 5px;
      flex-wrap: wrap;
    }

    .quick-filter-btn {
      background: #f8fafc;
      border: 1px solid #e2e8f0;
      border-radius: 6px;
      padding: 3px 8px;
      font-size: 0.72rem;
      font-weight: 600;
      color: #475569;
      cursor: pointer;
      transition: all 0.15s ease;
      display: inline-flex;
      align-items: center;
      gap: 4px;
    }
    .quick-filter-btn:hover {
      background: #f1f5f9;
      color: var(--xpay-navy);
      border-color: #cbd5e1;
    }
    .quick-filter-btn.clear:hover {
      background: #fef2f2;
      color: #b91c1c;
      border-color: #fecaca;
    }

    .events-grid {
      display: grid;
      grid-template-columns: repeat(2, 1fr);
      gap: 10px;
    }
    @media (max-width: 640px) {
      .events-grid {
        grid-template-columns: 1fr;
      }
    }

    .event-card {
      position: relative;
      display: flex;
      align-items: flex-start;
      gap: 10px;
      padding: 10px 12px;
      border-radius: 9px;
      border: 1.5px solid #e2e8f0;
      background: #ffffff;
      cursor: pointer;
      transition: all 0.18s cubic-bezier(0.4, 0, 0.2, 1);
      user-select: none;
    }
    .event-card:hover {
      border-color: #93c5fd;
      background: #f8fbff;
      transform: translateY(-1px);
      box-shadow: 0 3px 8px rgba(8, 32, 84, 0.05);
    }
    .event-card.selected {
      border-color: var(--xpay-dark-blue);
      background: rgba(11, 79, 138, 0.035);
      box-shadow: 0 2px 6px rgba(11, 79, 138, 0.08);
    }
    .event-card.selected::before {
      content: "";
      position: absolute;
      top: 0;
      left: 0;
      bottom: 0;
      width: 3.5px;
      background: var(--xpay-dark-blue);
      border-top-left-radius: 8px;
      border-bottom-left-radius: 8px;
    }

    .event-checkbox-circle {
      width: 18px;
      height: 18px;
      min-width: 18px;
      border-radius: 5px;
      border: 1.8px solid #cbd5e1;
      display: flex;
      align-items: center;
      justify-content: center;
      transition: all 0.15s ease;
      margin-top: 2px;
      background: #ffffff;
    }
    .event-card:hover .event-checkbox-circle {
      border-color: #94a3b8;
    }
    .event-card.selected .event-checkbox-circle {
      background: var(--xpay-dark-blue);
      border-color: var(--xpay-dark-blue);
      color: #ffffff;
    }

    .event-content {
      flex: 1;
      min-width: 0;
    }
    .event-headline {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 6px;
      margin-bottom: 2px;
    }
    .event-title {
      font-size: 0.84rem;
      font-weight: 700;
      color: var(--xpay-navy);
      line-height: 1.25;
    }
    .event-cat-tag {
      font-size: 0.62rem;
      font-weight: 700;
      text-transform: uppercase;
      letter-spacing: 0.06em;
      padding: 1px 6px;
      border-radius: 4px;
      line-height: 1.3;
    }
    .event-cat-payment {
      background: rgba(0, 159, 181, 0.12);
      color: #082054;
    }
    .event-cat-refund {
      background: rgba(0, 159, 181, 0.2);
      color: #a46419;
    }
    .event-cat-settlement {
      background: rgba(16, 185, 129, 0.15);
      color: #047857;
    }
    .sample-btn {
      font-size: 0.68rem;
      font-weight: 600;
      padding: 2px 7px;
      border-radius: 5px;
      background: #f1f5f9;
      color: #475569;
      border: 1px solid #cbd5e1;
      cursor: pointer;
      display: inline-flex;
      align-items: center;
      gap: 3px;
      transition: all 0.15s ease;
    }
    .sample-btn:hover {
      background: #e2e8f0;
      color: var(--xpay-dark-blue);
      border-color: #94a3b8;
    }

    .event-code-label {
      font-family: var(--font-mono, "JetBrains Mono", Consolas, monospace);
      font-size: 0.7rem;
      color: #64748b;
      margin-bottom: 4px;
      display: inline-block;
    }
    .event-desc {
      font-size: 0.72rem;
      color: var(--xpay-text-soft);
      line-height: 1.35;
    }

    /* ==========================================================================
       Endpoint List Cards
       ========================================================================== */

    .endpoint-card {
      padding: 18px;
      background: #ffffff;
      border: 1.5px solid var(--xpay-border);
      border-radius: var(--radius-md);
      box-shadow: 0 1px 4px rgba(8, 32, 84, 0.03);
      position: relative;
      overflow: hidden;
      transition: all 0.2s ease;
    }
    .endpoint-card:hover {
      border-color: #cbd8e4;
      box-shadow: 0 6px 16px -2px rgba(8, 32, 84, 0.07);
    }
    .endpoint-card::before {
      content: "";
      position: absolute;
      top: 0;
      left: 0;
      bottom: 0;
      width: 4px;
    }
    .endpoint-card.active::before {
      background: #10b981;
    }
    .endpoint-card.inactive::before {
      background: #f59e0b;
    }

    .endpoint-topbar {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 12px;
      margin-bottom: 10px;
      flex-wrap: wrap;
    }
    .endpoint-url-wrap {
      display: flex;
      align-items: center;
      gap: 8px;
      min-width: 0;
      flex: 1;
    }
    .endpoint-url {
      font-family: var(--font-mono, "JetBrains Mono", Consolas, monospace);
      font-weight: 700;
      font-size: 0.88rem;
      color: var(--xpay-dark-blue);
      word-break: break-all;
    }
    .copy-icon-btn {
      background: transparent;
      border: none;
      padding: 4px;
      color: #94a3b8;
      cursor: pointer;
      border-radius: 4px;
      display: inline-flex;
      align-items: center;
      justify-content: center;
      transition: all 0.15s ease;
    }
    .copy-icon-btn:hover {
      color: var(--xpay-navy);
      background: #f1f5f9;
    }

    .endpoint-secret-row {
      display: flex;
      align-items: center;
      gap: 8px;
      background: #f8fafc;
      padding: 6px 10px;
      border-radius: 6px;
      border: 1px solid #e2e8f0;
      margin-bottom: 12px;
      font-size: 0.76rem;
      color: var(--xpay-text-soft);
      flex-wrap: wrap;
    }

    .endpoint-actions-bar {
      display: flex;
      align-items: center;
      justify-content: flex-end;
      gap: 6px;
      flex-wrap: wrap;
      padding-top: 12px;
      border-top: 1px solid #f1f5f9;
    }


    /* Modal Styling */
    .modal-overlay {
      position: fixed;
      top: 0;
      left: 0;
      width: 100vw;
      height: 100vh;
      background: rgba(15, 23, 42, 0.65);
      backdrop-filter: blur(6px);
      display: flex;
      align-items: center;
      justify-content: center;
      z-index: 1000;
      padding: 16px;
    }
    .modal-card {
      background: #ffffff;
      border-radius: 14px;
      width: 100%;
      max-width: 580px;
      box-shadow: 0 25px 50px -12px rgba(15, 23, 42, 0.25);
      overflow: hidden;
      display: flex;
      flex-direction: column;
      max-height: 90vh;
      animation: modalFadeIn 0.2s cubic-bezier(0.16, 1, 0.3, 1);
    }
    @keyframes modalFadeIn {
      from {
        opacity: 0;
        transform: translateY(12px) scale(0.98);
      }
      to {
        opacity: 1;
        transform: translateY(0) scale(1);
      }
    }
    /* ==========================================================================
       Delivery History Grid & Modern FinTech Styles
       ========================================================================== */
    .deliveries-card {
      background: #ffffff;
      border-radius: 14px;
      border: 1.5px solid var(--xpay-border);
      box-shadow: 0 4px 18px -2px rgba(8, 32, 84, 0.05);
      overflow: hidden;
      margin-top: 36px;
    }

    .deliveries-header {
      padding: 20px 24px;
      border-bottom: 1px solid var(--xpay-border);
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 16px;
      flex-wrap: wrap;
      background: linear-gradient(180deg, #ffffff 0%, #fbfdff 100%);
    }

    /* KPI Summary Cards Grid */
    .deliveries-kpi-grid {
      display: grid;
      grid-template-columns: repeat(4, 1fr);
      gap: 14px;
      padding: 18px 24px;
      background: #fafcfe;
      border-bottom: 1px solid var(--xpay-border);
    }
    @media (max-width: 992px) {
      .deliveries-kpi-grid {
        grid-template-columns: repeat(2, 1fr);
      }
    }
    @media (max-width: 540px) {
      .deliveries-kpi-grid {
        grid-template-columns: 1fr;
      }
    }

    .kpi-tile {
      background: #ffffff;
      border: 1.5px solid #e2eaf1;
      border-radius: 10px;
      padding: 14px 16px;
      box-shadow: 0 1px 3px rgba(8, 32, 84, 0.03);
      display: flex;
      flex-direction: column;
      gap: 6px;
      transition: all 0.2s ease;
    }
    .kpi-tile:hover {
      transform: translateY(-2px);
      box-shadow: 0 6px 14px -3px rgba(8, 32, 84, 0.08);
      border-color: #cbd8e4;
    }
    .kpi-tile-top {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 8px;
    }
    .kpi-label {
      font-size: 0.72rem;
      font-weight: 700;
      text-transform: uppercase;
      letter-spacing: 0.06em;
      color: #64748b;
    }
    .kpi-icon {
      width: 28px;
      height: 28px;
      border-radius: 7px;
      display: flex;
      align-items: center;
      justify-content: center;
    }
    .kpi-value {
      font-size: 1.45rem;
      font-weight: 800;
      color: var(--xpay-navy);
      line-height: 1.1;
      font-family: var(--font-mono, "JetBrains Mono", Consolas, monospace);
    }
    .kpi-subtext {
      font-size: 0.72rem;
      color: #64748b;
      display: flex;
      align-items: center;
      gap: 4px;
    }

    .deliveries-filters {
      padding: 14px 24px;
      background: #f8fafc;
      border-bottom: 1px solid #e2e8f0;
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 12px;
      flex-wrap: wrap;
    }

    .deliveries-search-wrap {
      position: relative;
      flex: 1;
      min-width: 240px;
      max-width: 360px;
    }
    .deliveries-search-input {
      width: 100%;
      background: #ffffff;
      border: 1px solid #cbd5e1;
      border-radius: 8px;
      padding: 7px 12px 7px 34px;
      font-size: 0.8rem;
      color: #1e293b;
      outline: none;
      transition: all 0.15s ease;
    }
    .deliveries-search-input:focus {
      border-color: var(--xpay-bright-blue);
      box-shadow: 0 0 0 3px rgba(0, 159, 181, 0.15);
    }

    .filter-group {
      display: flex;
      align-items: center;
      gap: 8px;
      flex-wrap: wrap;
    }

    .filter-select {
      background: #ffffff;
      border: 1px solid #cbd5e1;
      border-radius: 6px;
      padding: 6px 12px;
      font-size: 0.8rem;
      font-weight: 500;
      color: #334155;
      outline: none;
      cursor: pointer;
    }
    .filter-select:focus {
      border-color: var(--xpay-gold);
    }

    .filter-pills-bar {
      display: flex;
      background: #e2e8f0;
      padding: 3px;
      border-radius: 7px;
      gap: 2px;
    }

    .filter-pill-btn {
      border: none;
      background: transparent;
      padding: 4px 10px;
      border-radius: 5px;
      font-size: 0.74rem;
      font-weight: 600;
      color: #64748b;
      cursor: pointer;
      transition: all 0.15s ease;
    }
    .filter-pill-btn.active {
      background: #ffffff;
      color: var(--xpay-dark-blue);
      box-shadow: 0 1px 2px rgba(0, 0, 0, 0.06);
    }

    .deliveries-table-container {
      overflow-x: auto;
      background: #ffffff;
    }
    .deliveries-table {
      width: 100%;
      border-collapse: collapse;
      font-size: 0.84rem;
      text-align: left;
    }
    .deliveries-table th {
      background: #f8fafc;
      color: #475569;
      font-weight: 700;
      font-size: 0.72rem;
      text-transform: uppercase;
      letter-spacing: 0.05em;
      padding: 12px 20px;
      border-bottom: 1px solid #e2e8f0;
      white-space: nowrap;
    }
    .deliveries-table td {
      padding: 13px 20px;
      border-bottom: 1px solid #f1f5f9;
      color: #1e293b;
      vertical-align: middle;
      transition: background 0.15s ease;
    }
    .deliveries-table tr.delivery-row {
      cursor: pointer;
    }
    .deliveries-table tr.delivery-row:hover td {
      background: #f8fbff;
    }

    /* Delivery Status Badges */
    .delivery-status-succeeded {
      background: #dcfce7;
      color: #15803d;
      border: 1px solid #bbf7d0;
      padding: 3px 9px;
      border-radius: 9999px;
      font-size: 0.72rem;
      font-weight: 700;
      display: inline-flex;
      align-items: center;
      gap: 5px;
    }
    .delivery-status-failed {
      background: #fee2e2;
      color: #b91c1c;
      border: 1px solid #fecaca;
      padding: 3px 9px;
      border-radius: 9999px;
      font-size: 0.72rem;
      font-weight: 700;
      display: inline-flex;
      align-items: center;
      gap: 5px;
    }
    .delivery-status-queued {
      background: #fef3c7;
      color: #b45309;
      border: 1px solid #fde68a;
      padding: 3px 9px;
      border-radius: 9999px;
      font-size: 0.72rem;
      font-weight: 700;
      display: inline-flex;
      align-items: center;
      gap: 5px;
    }
    .delivery-status-neutral {
      background: #f1f5f9;
      color: #64748b;
      border: 1px solid #e2e8f0;
      padding: 3px 9px;
      border-radius: 9999px;
      font-size: 0.72rem;
      font-weight: 700;
      display: inline-flex;
      align-items: center;
      gap: 5px;
    }

    /* HTTP Status Code Badges */
    .http-code-badge {
      font-family: var(--font-mono, "JetBrains Mono", Consolas, monospace);
      font-size: 0.74rem;
      font-weight: 700;
      padding: 3px 7px;
      border-radius: 5px;
      display: inline-flex;
      align-items: center;
    }
    .http-code-2xx {
      background: #f0fdf4;
      color: #16a34a;
      border: 1px solid #bbf7d0;
    }
    .http-code-3xx {
      background: #fffbeb;
      color: #d97706;
      border: 1px solid #fde68a;
    }
    .http-code-4xx {
      background: #fef2f2;
      color: #dc2626;
      border: 1px solid #fecaca;
    }
    .http-code-5xx {
      background: #fff1f2;
      color: #e11d48;
      border: 1px solid #fecdd3;
    }
    .http-code-none {
      background: #f1f5f9;
      color: #64748b;
      border: 1px solid #e2e8f0;
    }

    /* Duration Badges */
    .duration-pill {
      font-family: var(--font-mono, monospace);
      font-size: 0.72rem;
      padding: 2px 8px;
      border-radius: 5px;
      display: inline-flex;
      align-items: center;
      gap: 4px;
      font-weight: 600;
    }
    .duration-fast {
      background: #ecfdf5;
      color: #047857;
      border: 1px solid #a7f3d0;
    }
    .duration-normal {
      background: #eff6ff;
      color: #1d4ed8;
      border: 1px solid #bfdbfe;
    }
    .duration-slow {
      background: #fffbeb;
      color: #b45309;
      border: 1px solid #fde68a;
    }
    .duration-neutral {
      background: #f1f5f9;
      color: #64748b;
      border: 1px solid #e2e8f0;
    }

    /* Tabs inside Delivery Detail Modal */
    .delivery-modal-tabs {
      display: flex;
      border-bottom: 1px solid #e2e8f0;
      gap: 4px;
    }
    .delivery-modal-tab-btn {
      background: transparent;
      border: none;
      padding: 8px 16px;
      font-size: 0.82rem;
      font-weight: 600;
      color: #64748b;
      cursor: pointer;
      position: relative;
      transition: all 0.15s ease;
    }
    .delivery-modal-tab-btn:hover {
      color: var(--xpay-navy);
    }
    .delivery-modal-tab-btn.active {
      color: var(--xpay-dark-blue);
      font-weight: 700;
    }
    .delivery-modal-tab-btn.active::after {
      content: "";
      position: absolute;
      bottom: -1px;
      left: 0;
      right: 0;
      height: 2.5px;
      background: var(--xpay-dark-blue);
      border-radius: 2px 2px 0 0;
    }

    /* Action Confirmation Modal Styling */
    .confirm-modal-card {
      max-width: 480px !important;
      border-radius: 16px;
      overflow: hidden;
      border: 1px solid #e2e8f0;
      box-shadow: 0 25px 60px -15px rgba(15, 23, 42, 0.35);
      background: #ffffff;
    }
    .confirm-modal-header {
      padding: 24px 24px 16px;
      display: flex;
      align-items: flex-start;
      gap: 16px;
    }
    .confirm-icon-badge {
      width: 44px;
      height: 44px;
      border-radius: 12px;
      display: flex;
      align-items: center;
      justify-content: center;
      flex-shrink: 0;
    }
    .confirm-icon-badge.danger {
      background: #fef2f2;
      color: #dc2626;
      border: 1px solid #fecaca;
    }
    .confirm-icon-badge.warning {
      background: #fffbeb;
      color: #d97706;
      border: 1px solid #fde68a;
    }
    .confirm-icon-badge.gold {
      background: #fefce8;
      color: #b45309;
      border: 1px solid #fef08a;
    }
    .confirm-icon-badge.primary {
      background: #eff6ff;
      color: #2563eb;
      border: 1px solid #bfdbfe;
    }
    .confirm-modal-title {
      font-size: 1.15rem;
      font-weight: 700;
      color: var(--xpay-navy);
      margin: 0 0 4px 0;
    }
    .confirm-modal-subtitle {
      font-size: 0.76rem;
      font-weight: 700;
      text-transform: uppercase;
      letter-spacing: 0.05em;
      margin: 0;
    }
    .confirm-modal-subtitle.danger { color: #dc2626; }
    .confirm-modal-subtitle.warning { color: #d97706; }
    .confirm-modal-subtitle.gold { color: #b45309; }
    .confirm-modal-subtitle.primary { color: #2563eb; }
    .confirm-modal-body {
      padding: 0 24px 20px;
    }
    .confirm-modal-desc {
      font-size: 0.875rem;
      color: #475569;
      line-height: 1.55;
      margin: 0 0 14px 0;
    }
    .confirm-target-box {
      background: #f8fafc;
      border: 1px solid #e2e8f0;
      border-radius: 8px;
      padding: 10px 14px;
      display: flex;
      flex-direction: column;
      gap: 3px;
    }
    .confirm-target-label {
      font-size: 0.7rem;
      font-weight: 700;
      text-transform: uppercase;
      letter-spacing: 0.05em;
      color: #64748b;
    }
    .confirm-target-url {
      font-family: var(--font-mono, monospace);
      font-size: 0.82rem;
      font-weight: 700;
      color: var(--xpay-dark-blue);
      word-break: break-all;
    }
    .confirm-modal-actions {
      display: flex;
      align-items: center;
      justify-content: flex-end;
      gap: 12px;
      padding: 16px 24px;
      background: #fafcff;
      border-top: 1px solid #e2e8f0;
    }
    .btn-confirm-danger {
      background: #dc2626;
      color: #ffffff;
      border: none;
      padding: 9px 18px;
      font-size: 0.84rem;
      font-weight: 600;
      border-radius: 8px;
      cursor: pointer;
      display: inline-flex;
      align-items: center;
      gap: 6px;
      transition: background 0.15s ease;
    }
    .btn-confirm-danger:hover {
      background: #b91c1c;
    }
    .btn-confirm-gold {
      background: #d97706;
      color: #ffffff;
      border: none;
      padding: 9px 18px;
      font-size: 0.84rem;
      font-weight: 600;
      border-radius: 8px;
      cursor: pointer;
      display: inline-flex;
      align-items: center;
      gap: 6px;
      transition: background 0.15s ease;
    }
    .btn-confirm-gold:hover {
      background: #b45309;
    }
    .btn-confirm-primary {
      background: var(--xpay-dark-blue);
      color: #ffffff;
      border: none;
      padding: 9px 18px;
      font-size: 0.84rem;
      font-weight: 600;
      border-radius: 8px;
      cursor: pointer;
      display: inline-flex;
      align-items: center;
      gap: 6px;
      transition: background 0.15s ease;
    }
    .btn-confirm-primary:hover {
      background: #083b68;
    }

    .modal-card-lg {
      max-width: 820px !important;
    }
  `]
})
export class Webhooks {
  private readonly modeService = inject(ModeService);
  private readonly apiService = inject(ApiService);
  private readonly auth = inject(AuthService);

  readonly canManageWebhooks = computed(() => this.auth.isDemo() || this.auth.isMerchantOwner() || (!this.auth.isMerchantSupport() && this.auth.hasPermission('merchant.webhooks.manage')));

  readonly isTestMode = this.modeService.isTestMode;

  protected readonly endpoints = signal<MerchantWebhookEndpointDto[]>([]);
  protected readonly isLoading = signal<boolean>(true);
  protected readonly isCreating = signal<boolean>(false);
  protected readonly isUpdating = signal<boolean>(false);
  protected readonly isTestingPing = signal<string | null>(null);
  protected readonly isToggling = signal<string | null>(null);
  protected readonly isRevoking = signal<string | null>(null);
  protected readonly pingResult = signal<WebhookTestPingResponse | null>(null);
  protected readonly createdSecret = signal<string | null>(null);

  protected readonly errorMessage = signal<string | null>(null);
  protected readonly successMessage = signal<string | null>(null);
  protected readonly copiedId = signal<string | null>(null);

  // Delivery History State
  protected readonly deliveries = signal<MerchantWebhookDeliveryDto[]>([]);
  protected readonly isLoadingDeliveries = signal<boolean>(false);
  protected readonly deliveryEndpointFilter = signal<string>('ALL');
  protected readonly deliveryStatusFilter = signal<string>('ALL');
  protected readonly deliveryTimeFilter = signal<string>('ALL');
  protected readonly deliverySearchQuery = signal<string>('');
  protected readonly deliveryDetailTab = signal<'payload' | 'response'>('payload');
  protected readonly selectedDelivery = signal<MerchantWebhookDeliveryDto | null>(null);
  protected readonly isLoadingDeliveryDetail = signal<boolean>(false);
  protected readonly isRetryingDelivery = signal<string | null>(null);

  protected readonly deliveryStats = computed(() => {
    const list = this.deliveries();
    const total = list.length;
    const succeeded = list.filter((d) => d.status.toUpperCase() === 'SUCCEEDED').length;
    const failed = list.filter(
      (d) => d.status.toUpperCase() === 'FAILED' || d.status.toUpperCase() === 'QUEUED'
    ).length;
    const itemsWithDuration = list.filter(
      (d) => typeof d.lastDurationMs === 'number' && d.lastDurationMs > 0
    );
    const avgLatency =
      itemsWithDuration.length > 0
        ? Math.round(
            itemsWithDuration.reduce((acc, d) => acc + (d.lastDurationMs || 0), 0) /
              itemsWithDuration.length
          )
        : 0;
    const successRate = total > 0 ? Math.round((succeeded / total) * 100) : 100;

    return {
      total,
      succeeded,
      failed,
      avgLatency,
      successRate
    };
  });

  protected readonly hasActiveDeliveryFilters = computed(() => {
    return (
      this.deliveryEndpointFilter() !== 'ALL' ||
      this.deliveryStatusFilter() !== 'ALL' ||
      this.deliveryTimeFilter() !== 'ALL' ||
      this.deliverySearchQuery().trim().length > 0
    );
  });

  protected readonly filteredDeliveries = computed(() => {
    let list = this.deliveries();
    const epFilter = this.deliveryEndpointFilter();
    const statusFilter = this.deliveryStatusFilter();
    const timeFilter = this.deliveryTimeFilter();
    const query = this.deliverySearchQuery().trim().toLowerCase();

    if (epFilter !== 'ALL') {
      list = list.filter((d) => d.webhookEndpointId === epFilter);
    }

    if (statusFilter !== 'ALL') {
      list = list.filter((d) => d.status.toUpperCase() === statusFilter.toUpperCase());
    }

    if (timeFilter === 'TODAY') {
      const todayStart = new Date();
      todayStart.setHours(0, 0, 0, 0);
      list = list.filter((d) => new Date(d.createdAtUtc) >= todayStart);
    } else if (timeFilter === 'WEEK') {
      const weekStart = new Date(Date.now() - 7 * 86400000);
      list = list.filter((d) => new Date(d.createdAtUtc) >= weekStart);
    }

    if (query) {
      list = list.filter(
        (d) =>
          d.eventType.toLowerCase().includes(query) ||
          d.endpointUrl.toLowerCase().includes(query) ||
          d.id.toLowerCase().includes(query) ||
          (d.lastStatusCode && d.lastStatusCode.toString().includes(query))
      );
    }

    return list;
  });

  clearDeliveryFilters(): void {
    this.deliveryEndpointFilter.set('ALL');
    this.deliveryStatusFilter.set('ALL');
    this.deliveryTimeFilter.set('ALL');
    this.deliverySearchQuery.set('');
  }

  // Edit Modal State
  protected readonly isEditing = signal<MerchantWebhookEndpointDto | null>(null);
  protected editUrl = '';
  protected editDescription = '';
  protected editEvents: { [key: string]: boolean } = {};
  protected readonly editModalError = signal<string | null>(null);

  // Native In-App Confirmation Dialog State
  protected readonly pendingConfirm = signal<WebhookConfirmDialog | null>(null);


  // Events merchants can subscribe to. Samples match what XPay sends (amounts in santim); the server's
  // catalog (merchants/me/webhooks/events) replaces them when it is reachable.
  readonly availableEvents: WebhookEventDefinition[] = [
    {
      id: 'payment.succeeded',
      label: 'Payment Succeeded',
      code: 'payment.succeeded',
      category: 'Payment',
      desc: 'Sent when the customer has paid and the provider confirmed it',
      samplePayload: {
        id: 'evt_3fa85f64c0a14b7e9d1c2b3a4f5e6d70',
        type: 'payment.succeeded',
        createdAt: '2026-10-27T08:30:00.0000000Z',
        livemode: false,
        data: {
          id: '3fa85f64-5717-4562-b3fc-2c963f66afa6',
          merchantId: '7c9e6679-7425-40de-944b-e07fc1f90ae7',
          merchantOrderId: 'ORD-2026-001',
          amount: 250000,
          amountMinorUnits: 250000,
          currency: 'ETB',
          status: 'succeeded',
          description: 'Order ORD-2026-001',
          customerPhone: '+251911223344',
          customerEmail: null,
          provider: 'TELEBIRR',
          createdAtUtc: '2026-10-27T08:25:00Z'
        }
      }
    },
    {
      id: 'payment.failed',
      label: 'Payment Failed',
      code: 'payment.failed',
      category: 'Payment',
      desc: 'Sent when the payment failed, for example because the provider declined it',
      samplePayload: {
        id: 'evt_4bb96e75d1b24c8fae2d3c4b5a6f7e81',
        type: 'payment.failed',
        createdAt: '2026-10-27T08:30:00.0000000Z',
        livemode: false,
        data: {
          id: '3fa85f64-5717-4562-b3fc-2c963f66afa6',
          merchantId: '7c9e6679-7425-40de-944b-e07fc1f90ae7',
          merchantOrderId: 'ORD-2026-001',
          amount: 250000,
          amountMinorUnits: 250000,
          currency: 'ETB',
          status: 'failed',
          description: 'Order ORD-2026-001',
          customerPhone: '+251911223344',
          customerEmail: null,
          provider: 'TELEBIRR',
          createdAtUtc: '2026-10-27T08:25:00Z'
        }
      }
    },
    {
      id: 'payment.expired',
      label: 'Payment Expired',
      code: 'payment.expired',
      category: 'Payment',
      desc: 'Sent when the customer never completed the payment and it can no longer be paid',
      samplePayload: {
        id: 'evt_5aa07f86e2c34d9fbf3e4d5c6b7a8f92',
        type: 'payment.expired',
        createdAt: '2026-10-27T08:30:00.0000000Z',
        livemode: false,
        data: {
          id: '3fa85f64-5717-4562-b3fc-2c963f66afa6',
          merchantId: '7c9e6679-7425-40de-944b-e07fc1f90ae7',
          merchantOrderId: 'ORD-2026-001',
          amount: 250000,
          amountMinorUnits: 250000,
          currency: 'ETB',
          status: 'expired',
          description: 'Order ORD-2026-001',
          customerPhone: '+251911223344',
          customerEmail: null,
          provider: 'TELEBIRR',
          createdAtUtc: '2026-10-27T08:25:00Z'
        }
      }
    },
    {
      id: 'refund.completed',
      label: 'Refund Completed',
      code: 'refund.completed',
      category: 'Refund',
      desc: 'Sent when a refund has been processed, with the payment\'s new status and refund totals',
      samplePayload: {
        id: 'evt_5cc07f86e2c34e0a8f4e5d6c7b8a9fa3',
        type: 'refund.completed',
        createdAt: '2026-10-27T08:35:00.0000000Z',
        livemode: false,
        data: {
          id: '9b2f4c1e-8d3a-4e5f-a6b7-c8d9e0f1a2b3',
          paymentId: '3fa85f64-5717-4562-b3fc-2c963f66afa6',
          merchantId: '7c9e6679-7425-40de-944b-e07fc1f90ae7',
          merchantOrderId: 'ORD-2026-001',
          amount: 50000,
          currency: 'ETB',
          status: 'succeeded',
          reason: 'Customer cancellation',
          paymentAmount: 250000,
          paymentStatus: 'partially_refunded',
          totalRefunded: 50000,
          refundableRemaining: 200000,
          createdAtUtc: '2026-10-27T08:35:00Z'
        }
      }
    },
    {
      id: 'settlement.paid',
      label: 'Settlement Paid',
      code: 'settlement.paid',
      category: 'Settlement',
      desc: 'Sent when a payout of your balance has been paid to your bank account',
      samplePayload: {
        id: 'evt_6dd18a97f3d45f1b9a5f6e7d8c9b0ab4',
        type: 'settlement.paid',
        createdAt: '2026-10-27T09:00:00.0000000Z',
        livemode: false,
        data: {
          id: '1e2d3c4b-5a69-4788-97a6-b5c4d3e2f1a0',
          merchantId: '7c9e6679-7425-40de-944b-e07fc1f90ae7',
          amount: 1250000,
          amountMinorUnits: 1250000,
          currency: 'ETB',
          status: 'paid',
          destinationType: 'bank_account',
          destinationRef: '1000123451234',
          bankFileReference: 'PO-ET-992144',
          requiresComplianceHold: false,
          createdAtUtc: '2026-10-27T08:00:00Z'
        }
      }
    }
  ];

  // Registration Form State
  protected endpointUrl = '';
  protected description = '';
  protected selectedEvents: { [key: string]: boolean } = {
    'payment.succeeded': true,
    'payment.failed': true,
    'payment.expired': false,
    'refund.completed': false,
    'settlement.paid': false
  };

  // Sample Payload Modal State
  protected readonly sampleModalEvent = signal<WebhookEventDefinition | null>(null);

  viewSamplePayload(evt: WebhookEventDefinition): void {
    this.sampleModalEvent.set(evt);
  }

  closeSampleModal(): void {
    this.sampleModalEvent.set(null);
  }

  getSampleJsonString(evt: WebhookEventDefinition): string {
    return JSON.stringify(evt.samplePayload, null, 2);
  }

  // Helper Methods for Creation Form Event Selection
  toggleEvent(id: string): void {
    this.selectedEvents[id] = !this.selectedEvents[id];
  }

  isEventSelected(id: string): boolean {
    return !!this.selectedEvents[id];
  }

  selectAllEvents(): void {
    for (const evt of this.availableEvents) {
      this.selectedEvents[evt.id] = true;
    }
  }

  clearAllEvents(): void {
    for (const evt of this.availableEvents) {
      this.selectedEvents[evt.id] = false;
    }
  }

  selectCategoryEvents(category: 'Payment' | 'Refund' | 'Settlement'): void {
    for (const evt of this.availableEvents) {
      if (evt.category === category) {
        this.selectedEvents[evt.id] = true;
      }
    }
  }

  selectedEventCount(): number {
    return Object.values(this.selectedEvents).filter(Boolean).length;
  }

  // Helper Methods for Edit Modal Event Selection
  toggleEditEvent(id: string): void {
    this.editEvents[id] = !this.editEvents[id];
  }

  isEditEventSelected(id: string): boolean {
    return !!this.editEvents[id];
  }

  selectEditAllEvents(): void {
    for (const evt of this.availableEvents) {
      this.editEvents[evt.id] = true;
    }
  }

  clearEditAllEvents(): void {
    for (const evt of this.availableEvents) {
      this.editEvents[evt.id] = false;
    }
  }

  selectEditCategoryEvents(category: 'Payment' | 'Refund' | 'Settlement'): void {
    for (const evt of this.availableEvents) {
      if (evt.category === category) {
        this.editEvents[evt.id] = true;
      }
    }
  }

  editSelectedEventCount(): number {
    return Object.values(this.editEvents).filter(Boolean).length;
  }

  getEventCategory(evtName: string): 'Payment' | 'Refund' | 'Settlement' | 'Other' {
    const lower = evtName.toLowerCase();
    if (lower.includes('settlement')) return 'Settlement';
    if (lower.includes('refund')) return 'Refund';
    if (lower.includes('payment') || lower.includes('checkout') || lower.includes('invoice')) return 'Payment';
    return 'Other';
  }

  useLocalTestReceiver(): void {
    this.endpointUrl = 'http://localhost:7092/api/v1/merchants/developer/webhooks/test-receiver';
    this.description = 'Local Development Test Receiver';
    this.errorMessage.set(null);
  }

  constructor() {
    effect(() => {
      const mode = this.isTestMode() ? 'Test' : 'Live';
      this.loadEndpoints(mode);
      this.loadDeliveries();
    });

    // Enrich events with server catalog and payload definitions if available
    this.apiService.get<WebhookEventInfo[]>('merchants/me/webhooks/events').subscribe({
      next: (res) => {
        if (res.data && res.data.length > 0) {
          for (const item of res.data) {
            const match = this.availableEvents.find((e) => e.code === item.code);
            if (match && item.samplePayloadJson) {
              try {
                match.samplePayload = JSON.parse(item.samplePayloadJson);
              } catch {
                // Keep default
              }
            }
          }
        }
      },
      error: () => {
        // Fallback to static sample payloads
      }
    });
  }

  loadEndpoints(environment: string): void {
    this.isLoading.set(true);
    this.errorMessage.set(null);
    this.pingResult.set(null);

    this.apiService.get<MerchantWebhookEndpointDto[]>('merchants/me/webhooks', { environment }).subscribe({
      next: (res) => {
        this.isLoading.set(false);
        this.endpoints.set(res.data ?? []);
      },
      error: () => {
        this.isLoading.set(false);
        this.endpoints.set([]);
      }
    });
  }

  addEndpoint(): void {
    if (!this.canManageWebhooks()) {
      return;
    }
    const rawUrl = this.endpointUrl.trim();
    if (!rawUrl) {
      this.errorMessage.set('Webhook destination URL is required.');
      return;
    }

    if (!rawUrl.startsWith('https://') && !rawUrl.startsWith('http://localhost') && !rawUrl.startsWith('http://127.0.0.1')) {
      this.errorMessage.set('Webhook URL must use secure HTTPS (or HTTP localhost in development).');
      return;
    }

    if (rawUrl.includes('/developer/webhooks')) {
      this.errorMessage.set('Do not enter the Merchant Portal frontend page URL. Webhooks must point to your backend API or an inspection tool (e.g. https://webhook.site).');
      return;
    }

    const eventTypes = Object.entries(this.selectedEvents)
      .filter(([_, isSelected]) => isSelected)
      .map(([eventId]) => eventId);

    if (eventTypes.length === 0) {
      this.errorMessage.set('Please select at least one event type to subscribe to.');
      return;
    }

    this.isCreating.set(true);
    this.errorMessage.set(null);
    this.successMessage.set(null);

    const payload: CreateMerchantWebhookRequest = {
      url: rawUrl,
      eventTypes,
      description: this.description.trim() || null,
      environment: this.isTestMode() ? 'Test' : 'Live'
    };

    this.apiService.post<MerchantWebhookEndpointDto>('merchants/me/webhooks', payload).subscribe({
      next: (res) => {
        this.isCreating.set(false);
        if (res.data) {
          this.endpoints.update((prev) => [res.data!, ...prev]);
          if (res.data.signingSecret) {
            this.createdSecret.set(res.data.signingSecret);
          }
          this.endpointUrl = '';
          this.description = '';
          this.successMessage.set('Webhook endpoint successfully registered! Save the signing secret below to verify signatures.');
        }
      },
      error: (err) => {
        this.isCreating.set(false);
        this.errorMessage.set(ApiService.errorMessage(err));
      }
    });
  }

  openEditModal(ep: MerchantWebhookEndpointDto): void {
    if (!this.canManageWebhooks()) return;
    this.editUrl = ep.url;
    this.editDescription = ep.description || '';
    this.editEvents = {};
    for (const evt of this.availableEvents) {
      // The API names events "payment.succeeded" or "PaymentSucceeded" depending on the call.
      const flat = (name: string) => name.toLowerCase().replace(/[._]/g, '');
      this.editEvents[evt.id] = ep.eventTypes.some(e => flat(e) === flat(evt.id) || flat(e) === flat(evt.code));
    }
    this.editModalError.set(null);
    this.isEditing.set(ep);
    this.errorMessage.set(null);
  }

  closeEditModal(): void {
    this.editModalError.set(null);
    this.isEditing.set(null);
  }

  saveEdit(): void {
    const ep = this.isEditing();
    if (!ep) return;

    const rawUrl = this.editUrl.trim();
    if (!rawUrl) {
      this.editModalError.set('Webhook destination URL is required.');
      return;
    }

    const eventTypes = Object.entries(this.editEvents)
      .filter(([_, isSelected]) => isSelected)
      .map(([eventId]) => eventId);

    if (eventTypes.length === 0) {
      this.editModalError.set('Please select at least one event type to subscribe to.');
      return;
    }

    this.isUpdating.set(true);
    this.editModalError.set(null);
    this.errorMessage.set(null);
    this.successMessage.set(null);

    const payload: UpdateMerchantWebhookRequest = {
      url: rawUrl,
      description: this.editDescription.trim() || null,
      eventTypes
    };

    this.apiService.put<MerchantWebhookEndpointDto>(`merchants/me/webhooks/${ep.id}`, payload).subscribe({
      next: (res) => {
        this.isUpdating.set(false);
        if (res.data) {
          this.endpoints.update((list) =>
            list.map((item) => (item.id === ep.id ? res.data! : item))
          );
          this.closeEditModal();
          this.successMessage.set('Webhook endpoint successfully updated.');
        }
      },
      error: (err) => {
        this.isUpdating.set(false);
        const errMsg = ApiService.errorMessage(err);
        this.editModalError.set(errMsg);
      }
    });
  }

  toggleStatus(ep: MerchantWebhookEndpointDto): void {
    if (!this.canManageWebhooks()) return;
    const newActiveState = ep.status !== 'ACTIVE';
    const actionVerb = newActiveState ? 'resume' : 'pause';
    const actionTitle = newActiveState ? 'Resume Deliveries?' : 'Pause Deliveries?';
    const confirmBtn = newActiveState ? 'Yes, Resume Deliveries' : 'Yes, Pause Deliveries';

    this.pendingConfirm.set({
      title: actionTitle,
      subtitle: newActiveState ? 'Delivery Resumption' : 'Temporary Disablement',
      message: `Are you sure you want to ${actionVerb} event deliveries to this endpoint? While paused, events will not be delivered to this destination.`,
      targetUrl: ep.url,
      confirmLabel: confirmBtn,
      confirmType: newActiveState ? 'primary' : 'warning',
      icon: newActiveState ? 'play' : 'pause',
      confirmAction: () => {
        this.isToggling.set(ep.id);
        this.errorMessage.set(null);
        this.successMessage.set(null);

        const payload: ToggleWebhookEndpointStatusRequest = {
          isActive: newActiveState
        };

        this.apiService.patch<MerchantWebhookEndpointDto>(`merchants/me/webhooks/${ep.id}/toggle`, payload).subscribe({
          next: (res) => {
            this.isToggling.set(null);
            if (res.data) {
              this.endpoints.update((list) =>
                list.map((item) => (item.id === ep.id ? res.data! : item))
              );
              this.successMessage.set(`Endpoint deliveries ${newActiveState ? 'resumed' : 'paused'} successfully.`);
            }
          },
          error: (err) => {
            this.isToggling.set(null);
            this.errorMessage.set(ApiService.errorMessage(err));
          }
        });
      }
    });
  }

  rotateSecret(endpointId: string): void {
    if (!this.canManageWebhooks()) return;
    const ep = this.endpoints().find((e) => e.id === endpointId);
    const urlDisplay = ep ? ep.url : 'this endpoint';

    this.pendingConfirm.set({
      title: 'Rotate Signing Secret?',
      subtitle: 'Immediate Invalidation Warning',
      message: 'Generating a new secret will immediately invalidate the current secret. Ensure you update your server environment variables with the new signing secret to continue verifying payloads.',
      targetUrl: urlDisplay,
      confirmLabel: 'Yes, Rotate Secret',
      confirmType: 'gold',
      icon: 'refresh',
      confirmAction: () => {
        this.errorMessage.set(null);
        this.successMessage.set(null);

        this.apiService.post<MerchantWebhookEndpointDto>(`merchants/me/webhooks/${endpointId}/rotate-secret`, {}).subscribe({
          next: (res) => {
            if (res.data) {
              this.endpoints.update((list) =>
                list.map((item) => (item.id === endpointId ? res.data! : item))
              );
              if (res.data.signingSecret) {
                this.createdSecret.set(res.data.signingSecret);
              }
              this.successMessage.set('Signing secret regenerated! Please copy the new key from the green banner above and update your server.');
            }
          },
          error: (err) => {
            this.errorMessage.set(ApiService.errorMessage(err));
          }
        });
      }
    });
  }

  revokeSecret(ep: MerchantWebhookEndpointDto): void {
    if (!this.canManageWebhooks()) return;

    this.pendingConfirm.set({
      title: 'Revoke Signing Secret?',
      subtitle: 'Permanent Invalidation',
      message: 'Are you sure you want to permanently revoke this signing secret? This will invalidate the signing credential and immediately deactivate outgoing deliveries to this endpoint.',
      targetUrl: ep.url,
      confirmLabel: 'Yes, Revoke Secret',
      confirmType: 'danger',
      icon: 'danger',
      confirmAction: () => {
        this.isRevoking.set(ep.id);
        this.errorMessage.set(null);
        this.successMessage.set(null);

        this.apiService.post(`merchants/me/webhooks/${ep.id}/revoke-secret`, {}).subscribe({
          next: () => {
            this.isRevoking.set(null);
            this.endpoints.update((list) =>
              list.map((item) => (item.id === ep.id ? { ...item, status: 'INACTIVE', signingSecretMasked: 'REVOKED' } : item))
            );
            this.successMessage.set(`Signing secret for ${ep.url} permanently revoked and endpoint deactivated.`);
          },
          error: (err) => {
            this.isRevoking.set(null);
            this.errorMessage.set(ApiService.errorMessage(err));
          }
        });
      }
    });
  }

  deleteEndpoint(endpointId: string): void {
    if (!this.canManageWebhooks()) return;
    const ep = this.endpoints().find((e) => e.id === endpointId);
    const urlDisplay = ep ? ep.url : 'this endpoint';

    this.pendingConfirm.set({
      title: 'Delete Webhook Endpoint?',
      subtitle: 'Destructive Action',
      message: 'Are you sure you want to delete this endpoint? It will be permanently removed from your account and will immediately stop receiving payment and refund events.',
      targetUrl: urlDisplay,
      confirmLabel: 'Yes, Delete Endpoint',
      confirmType: 'danger',
      icon: 'trash',
      confirmAction: () => {
        this.errorMessage.set(null);
        this.successMessage.set(null);

        this.apiService.delete(`merchants/me/webhooks/${endpointId}`).subscribe({
          next: () => {
            this.endpoints.update((list) => list.filter((e) => e.id !== endpointId));
            this.successMessage.set('Webhook endpoint deleted successfully.');
          },
          error: (err) => {
            this.errorMessage.set(ApiService.errorMessage(err));
          }
        });
      }
    });
  }

  closeConfirmModal(): void {
    this.pendingConfirm.set(null);
  }

  onExecuteConfirm(): void {
    const current = this.pendingConfirm();
    if (!current) return;
    this.pendingConfirm.set(null);
    current.confirmAction();
  }

  sendTestPing(endpointId: string): void {
    if (!this.canManageWebhooks()) return;
    this.isTestingPing.set(endpointId);
    this.pingResult.set(null);
    this.errorMessage.set(null);

    this.apiService.post<WebhookTestPingResponse>(`merchants/me/webhooks/${endpointId}/test-ping`, {}).subscribe({
      next: (res) => {
        this.isTestingPing.set(null);
        if (res.data) {
          this.pingResult.set(res.data);
          this.loadDeliveries();
        }
      },
      error: (err) => {
        this.isTestingPing.set(null);
        this.pingResult.set({
          success: false,
          statusCode: null,
          message: ApiService.errorMessage(err),
          elapsedMilliseconds: 0
        });
        this.loadDeliveries();
      }
    });
  }

  // ==========================================================================
  // Delivery History Actions
  // ==========================================================================

  loadDeliveries(): void {
    this.isLoadingDeliveries.set(true);
    const params: Record<string, string> = { limit: '50' };
    const ep = this.deliveryEndpointFilter();
    if (ep && ep !== 'ALL') {
      params['endpointId'] = ep;
    }
    const st = this.deliveryStatusFilter();
    if (st && st !== 'ALL') {
      params['status'] = st;
    }

    this.apiService.get<MerchantWebhookDeliveryDto[]>('merchants/me/webhooks/deliveries', params).subscribe({
      next: (res) => {
        this.isLoadingDeliveries.set(false);
        if (res.data) {
          this.deliveries.set(res.data);
        }
      },
      error: () => {
        this.isLoadingDeliveries.set(false);
        this.deliveries.set([]);
      }
    });
  }

  viewDeliveryDetail(delivery: MerchantWebhookDeliveryDto): void {
    this.selectedDelivery.set(delivery);
    this.isLoadingDeliveryDetail.set(true);

    this.apiService.get<MerchantWebhookDeliveryDto>(`merchants/me/webhooks/deliveries/${delivery.id}`).subscribe({
      next: (res) => {
        this.isLoadingDeliveryDetail.set(false);
        if (res.data) {
          this.selectedDelivery.set(res.data);
        }
      },
      error: () => {
        this.isLoadingDeliveryDetail.set(false);
      }
    });
  }

  closeDeliveryDetail(): void {
    this.selectedDelivery.set(null);
  }

  retryDelivery(deliveryId: string, event?: Event): void {
    event?.stopPropagation();
    this.isRetryingDelivery.set(deliveryId);
    this.errorMessage.set(null);

    this.apiService.post<MerchantWebhookDeliveryDto>(`merchants/me/webhooks/deliveries/${deliveryId}/retry`, {}).subscribe({
      next: (res) => {
        this.isRetryingDelivery.set(null);
        if (res.data) {
          const updated = res.data;
          this.deliveries.update((list) => list.map((d) => (d.id === deliveryId ? updated : d)));
          if (this.selectedDelivery()?.id === deliveryId) {
            this.selectedDelivery.set(updated);
          }
          const msg = `Webhook event '${updated.eventType}' redelivered successfully.`;
          this.successMessage.set(msg);
        }
      },
      error: (err) => {
        this.isRetryingDelivery.set(null);
        const errMsg = ApiService.errorMessage(err);
        this.errorMessage.set(errMsg);
      }
    });
  }

  formatDuration(ms?: number | null): string {
    if (ms === null || ms === undefined) return '—';
    if (ms < 1000) return `${ms} ms`;
    return `${(ms / 1000).toFixed(2)} s`;
  }

  formatDate(utcStr?: string | null): string {
    if (!utcStr) return '—';
    try {
      const d = new Date(utcStr);
      return d.toLocaleString(undefined, {
        month: 'short',
        day: 'numeric',
        hour: '2-digit',
        minute: '2-digit',
        second: '2-digit'
      });
    } catch {
      return utcStr;
    }
  }

  getDeliveryStatusClass(status: string): string {
    switch (status.toUpperCase()) {
      case 'SUCCEEDED':
        return 'delivery-status-succeeded';
      case 'FAILED':
        return 'delivery-status-failed';
      case 'QUEUED':
        return 'delivery-status-queued';
      default:
        return 'delivery-status-neutral';
    }
  }

  getHttpStatusCodeClass(code?: number | null): string {
    if (!code) return 'http-code-none';
    if (code >= 200 && code < 300) return 'http-code-2xx';
    if (code >= 300 && code < 400) return 'http-code-3xx';
    if (code >= 400 && code < 500) return 'http-code-4xx';
    return 'http-code-5xx';
  }

  getHttpStatusLabel(code?: number | null): string {
    if (!code) return 'ERR';
    switch (code) {
      case 200: return '200 OK';
      case 201: return '201 Created';
      case 202: return '202 Accepted';
      case 204: return '204 No Content';
      case 400: return '400 Bad Request';
      case 401: return '401 Unauthorized';
      case 403: return '403 Forbidden';
      case 404: return '404 Not Found';
      case 408: return '408 Timeout';
      case 429: return '429 Rate Limit';
      case 500: return '500 Server Error';
      case 502: return '502 Bad Gateway';
      case 503: return '503 Unavailable';
      case 504: return '504 Timeout';
      default: return `HTTP ${code}`;
    }
  }

  getDurationCategoryClass(ms?: number | null): string {
    if (ms === null || ms === undefined) return 'duration-neutral';
    if (ms < 300) return 'duration-fast';
    if (ms < 1000) return 'duration-normal';
    return 'duration-slow';
  }

  getEventCategoryClass(eventCode: string): string {
    if (eventCode.startsWith('payment.')) return 'event-cat-payment';
    if (eventCode.startsWith('refund.')) return 'event-cat-refund';
    if (eventCode.startsWith('settlement.')) return 'event-cat-settlement';
    return 'event-cat-payment';
  }

  copy(text: string, id: string = 'general'): void {
    if (!text) return;
    void navigator.clipboard?.writeText(text);
    this.copiedId.set(id);
    setTimeout(() => {
      if (this.copiedId() === id) {
        this.copiedId.set(null);
      }
    }, 2200);
  }

  isCopied(id: string): boolean {
    return this.copiedId() === id;
  }

  dismissSecret(): void {
    this.createdSecret.set(null);
  }

  dismissPing(): void {
    this.pingResult.set(null);
  }


}