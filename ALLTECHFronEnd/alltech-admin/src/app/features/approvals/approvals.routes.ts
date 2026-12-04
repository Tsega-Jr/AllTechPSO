import { Routes } from '@angular/router';
import { Approvals } from './approvals';
import { ApprovalDetail } from './approval-detail';
import { ApprovalPolicies } from './approval-policies';
import { ApprovalPolicyDetail } from './approval-policy-detail';
import { WorkflowManagement } from './workflow-management';
import { ExecutionHistory } from './execution-history';
import { FailedOperations } from './failed-operations';

/** Approvals & Workflows module. Static paths are listed before ':id'. */
export const approvalRoutes: Routes = [
  { path: 'approvals', title: 'Approval Queue · ALL-Tech Payment Admin', component: Approvals },
  { path: 'approvals/mine', title: 'My Requests · ALL-Tech Payment Admin', component: Approvals, data: { mine: true } },
  { path: 'approvals/policies', title: 'Approval Policies · ALL-Tech Payment Admin', component: ApprovalPolicies },
  { path: 'approvals/policies/:actionType', title: 'Approval Policy · ALL-Tech Payment Admin', component: ApprovalPolicyDetail },
  { path: 'approvals/workflows', title: 'Workflow Management · ALL-Tech Payment Admin', component: WorkflowManagement },
  { path: 'approvals/executions', title: 'Execution History · ALL-Tech Payment Admin', component: ExecutionHistory },
  { path: 'approvals/failed', title: 'Failed Operations · ALL-Tech Payment Admin', component: FailedOperations },
  { path: 'approvals/:id', title: 'Approval · ALL-Tech Payment Admin', component: ApprovalDetail }
];
