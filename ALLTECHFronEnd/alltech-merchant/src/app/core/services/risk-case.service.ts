import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from './api.service';
import { ApiResponse } from '../../shared/models/api-response';
import { RiskCaseDto, RiskEvidenceDto } from '../../shared/models/risk-case';
import { PagedResult } from '../../shared/models/settlement';

@Injectable({ providedIn: 'root' })
export class RiskCaseService {
  private readonly api = inject(ApiService);

  /**
   * Returns disputed or fraud-flagged transactions belonging to the merchant.
   * GET /api/v1/merchants/me/risk/cases
   */
  getCases(page = 1, pageSize = 20): Observable<ApiResponse<PagedResult<RiskCaseDto>>> {
    return this.api.get<PagedResult<RiskCaseDto>>('merchants/me/risk/cases', { page, pageSize });
  }

  /**
   * Accepts merchant representment evidence document uploads within dispute SLA windows.
   * POST /api/v1/merchants/me/risk/cases/{caseId}/evidence
   */
  submitEvidence(caseId: string, file: File): Observable<ApiResponse<RiskEvidenceDto>> {
    const formData = new FormData();
    formData.append('file', file, file.name);
    return this.api.post<RiskEvidenceDto>(`merchants/me/risk/cases/${caseId}/evidence`, formData);
  }
}

