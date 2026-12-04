export type ApprovalStatus = 'pending' | 'approved' | 'rejected' | 'cancelled' | 'expired' | 'changes_requested';
export type ExecutionState = 'not_started' | 'applying' | 'applied' | 'failed' | 'rejected_by_owner';
/** owner_dispatch = outbox to owner module · owner_sync = direct owner call · admin_local = applied inside Admin */
export type ExecutionMode = 'owner_dispatch' | 'owner_sync' | 'admin_local';

export interface ApprovalDecisionDto {
  id: string;
  decidedBy: string;
  decision: 'approved' | 'rejected' | 'cancelled' | 'changes_requested';
  reason: string | null;
  decidedAtUtc: string;
}

export interface ApprovalPolicySnapshot {
  actionType: string;
  displayName: string | null;
  proposerPermission: string;
  approverPermission: string;
  requiredApprovals: number;
  amountThresholdMinor: number | null;
  expiryHours: number;
  stepUpRequired: boolean;
  forbiddenSameRole: boolean;
}

export interface ApprovalDto {
  id: string;
  actionType: string;
  targetModule: string;
  targetEntityType: string;
  targetEntityId: string | null;
  proposalJson: string;
  currentJson: string;
  riskLevel: string;
  amountMinor: number | null;
  currency: string | null;
  requestedBy: string;
  requestedAtUtc: string;
  reason: string;
  status: ApprovalStatus;
  expiresAtUtc: string;
  requiredApprovals: number;
  executionState: ExecutionState;
  lastError: string | null;
  ownerVersion: string | null;
  rowVersion: number;
  decisions: ApprovalDecisionDto[];
  priority: 'low' | 'medium' | 'high' | 'critical';
  approvedCount: number;
  policy: ApprovalPolicySnapshot | null;
  executionMode: ExecutionMode;
  dispatchEndpoint: string | null;
}

export interface PagedApprovals {
  items: ApprovalDto[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}

export interface ApprovalSummaryDto {
  pending: number;
  approved: number;
  rejected: number;
  changesRequested: number;
  cancelled: number;
  expired: number;
  executionFailed: number;
  completed: number;
  myOpenRequests: number;
  /** Pending requests the current user may approve now. */
  awaitingMe?: number;
}

export interface CreateApprovalRequest {
  actionType: string;
  targetModule: string;
  targetEntityType: string;
  targetEntityId?: string | null;
  proposalJson: string;
  currentJson: string;
  reason: string;
  riskLevel?: string;
  amountMinor?: number | null;
  currency?: string | null;
}

export interface DecideApprovalRequest {
  reason: string;
  rowVersion: number;
}

// ── Policies ────────────────────────────────────────────────────────────────

export interface ApprovalPolicyDto {
  actionType: string;
  displayName: string | null;
  targetModule: string | null;
  description: string | null;
  proposerPermission: string;
  approverPermission: string;
  requiredApprovals: number;
  amountThresholdMinor: number | null;
  expiryHours: number;
  stepUpRequired: boolean;
  forbiddenSameRole: boolean;
  isActive: boolean;
  updatedAtUtc: string | null;
  updatedBy: string | null;
  rowVersion: number;
  pendingChangeApprovalId: string | null;
}

export interface ProposePolicyChangeRequest {
  proposerPermission: string;
  approverPermission: string;
  requiredApprovals: number;
  amountThresholdMinor: number | null;
  expiryHours: number;
  stepUpRequired: boolean;
  forbiddenSameRole: boolean;
  isActive: boolean;
  reason: string;
  rowVersion: number;
}

export type ApproverCapacityVerdict = 'ok' | 'warning' | 'blocked' | 'unknown_permission' | 'unverified' | 'forbidden';

/** Whether enough active staff could approve under proposed policy values (counts and role names only). */
export interface ApproverCapacityDto {
  verdict: ApproverCapacityVerdict;
  requesterCount: number;
  approverCount: number;
  minEligibleApprovers: number;
  requiredApprovals: number;
  messages: string[];
}

// ── Workflows ───────────────────────────────────────────────────────────────

export interface WorkflowStepDto {
  name: string;
  owner: string;
  condition: string;
  kind: 'request' | 'policy' | 'approval' | 'execution' | 'completed';
}

export interface WorkflowDto {
  actionType: string;
  name: string;
  module: string;
  executionMode: ExecutionMode;
  endpoint: string | null;
  isActive: boolean;
  steps: WorkflowStepDto[];
}

// ── Executions & failed operations ──────────────────────────────────────────

export interface ExecutionDto {
  approvalId: string;
  actionType: string;
  module: string;
  executionMode: ExecutionMode;
  endpoint: string | null;
  executionState: ExecutionState;
  outboxStatus: string | null;
  attempts: number;
  lastAttemptAtUtc: string | null;
  nextAttemptAtUtc: string | null;
  lastError: string | null;
  ownerVersion: string | null;
  decidedAtUtc: string | null;
}

export interface PagedExecutions {
  items: ExecutionDto[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}

export interface FailedOperationDto {
  id: string;
  approvalId: string;
  actionType: string;
  module: string;
  endpoint: string | null;
  reason: string;
  attempts: number;
  lastAttemptAtUtc: string | null;
  nextAttemptAtUtc: string | null;
  status: 'failed' | 'retrying' | 'rejected_by_owner';
  source: 'outbox' | 'approval';
  canRetry: boolean;
}

export interface FailedOperationPayloadDto {
  id: string;
  approvalId: string;
  endpoint: string | null;
  idempotencyKey: string | null;
  payloadJson: string;
}
