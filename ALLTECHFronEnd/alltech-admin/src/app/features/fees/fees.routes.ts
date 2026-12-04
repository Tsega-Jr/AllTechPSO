import { Routes } from '@angular/router';
import { FeeDashboard } from './fee-dashboard';
import { FeePlans } from './fee-plans';
import { FeePlanDetail } from './fee-plan-detail';
import { FeeVersionHistory } from './fee-version-history';
import { MerchantFeeAssignments } from './merchant-fee-assignments';
import { MerchantFeeOverrides } from './merchant-fee-overrides';
import { ProviderFees } from './provider-fees';
import { FeeAudit } from './fee-audit';

/** Financial Configuration → Fee Management. Static paths are listed before 'plans/:id'. */
export const feeRoutes: Routes = [
  { path: 'fees', title: 'Fee Management · ALL-Tech Payment Admin', component: FeeDashboard },
  { path: 'fees/plans', title: 'Fee Plans · ALL-Tech Payment Admin', component: FeePlans },
  { path: 'fees/plans/:id', title: 'Fee Plan · ALL-Tech Payment Admin', component: FeePlanDetail },
  { path: 'fees/versions', title: 'Fee Version History · ALL-Tech Payment Admin', component: FeeVersionHistory },
  { path: 'fees/assignments', title: 'Merchant Fee Assignments · ALL-Tech Payment Admin', component: MerchantFeeAssignments },
  { path: 'fees/overrides', title: 'Merchant Fee Overrides · ALL-Tech Payment Admin', component: MerchantFeeOverrides },
  { path: 'fees/providers', title: 'Provider Fee Configuration · ALL-Tech Payment Admin', component: ProviderFees },
  { path: 'fees/approvals', redirectTo: '/approvals?category=fee.', pathMatch: 'full' },
  { path: 'fees/audit', title: 'Fee Change Audit · ALL-Tech Payment Admin', component: FeeAudit }
];
