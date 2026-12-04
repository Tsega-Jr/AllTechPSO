export interface RiskEvidenceDto {
  id: string;
  riskCaseId: string;
  fileName: string;
  mimeType: string;
  fileSizeBytes: number;
  submittedAtUtc: string;
}

export interface RiskCaseDto {
  id: string;
  merchantId: string;
  paymentIntentId?: string | null;
  caseType: string;
  status: string;
  description?: string | null;
  deadlineUtc?: string | null;
  resolutionNote?: string | null;
  resolvedAtUtc?: string | null;
  evidences: RiskEvidenceDto[];
  createdAtUtc: string;
}

