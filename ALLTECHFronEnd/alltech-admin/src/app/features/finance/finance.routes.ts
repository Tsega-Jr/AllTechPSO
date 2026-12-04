import { Routes } from '@angular/router';
import { Reconciliation as ReconciliationStatements } from '../reconciliation/reconciliation';
import { FinancialExceptionDetail } from './financial-exceptions/financial-exception-detail';
import { FinancialExceptions } from './financial-exceptions/financial-exceptions';
import { DisputeDetail } from './disputes/dispute-detail';
import { Disputes } from './disputes/disputes';
import { Ledger } from './ledger/ledger';
import { LedgerAccount } from './ledger/ledger-account';
import { PayoutDetail } from './payouts/payout-detail';
import { Payouts } from './payouts/payouts';
import { ReconciliationRun } from './reconciliation/reconciliation-run';
import { ReconciliationRuns } from './reconciliation/reconciliation-runs';
import { RefundDetail } from './refunds/refund-detail';
import { Refunds } from './refunds/refunds';
import { Schedules } from './schedules/schedules';
import { SettlementDetail } from './settlements/settlement-detail';
import { Settlements } from './settlements/settlements';

/** Financial Operations: Payment's staff read APIs plus approval-gated actions. */
export const financeRoutes: Routes = [
  { path: 'refunds', title: 'Refunds · ALL-Tech Payment Admin', component: Refunds },
  { path: 'refunds/:id', title: 'Refund · ALL-Tech Payment Admin', component: RefundDetail },
  { path: 'settlements', title: 'Settlements · ALL-Tech Payment Admin', component: Settlements },
  { path: 'settlements/:id', title: 'Settlement · ALL-Tech Payment Admin', component: SettlementDetail },
  { path: 'payouts', title: 'Payouts · ALL-Tech Payment Admin', component: Payouts },
  { path: 'payouts/:id', title: 'Payout · ALL-Tech Payment Admin', component: PayoutDetail },
  { path: 'schedules', title: 'Schedules · ALL-Tech Payment Admin', component: Schedules },
  { path: 'reconciliation', title: 'Reconciliation · ALL-Tech Payment Admin', component: ReconciliationRuns },
  { path: 'reconciliation/statements', title: 'Provider Statements · ALL-Tech Payment Admin', component: ReconciliationStatements },
  { path: 'reconciliation/runs/:id', title: 'Reconciliation Run · ALL-Tech Payment Admin', component: ReconciliationRun },
  { path: 'ledger', title: 'Ledger · ALL-Tech Payment Admin', component: Ledger },
  { path: 'ledger/accounts/:id', title: 'Ledger Account · ALL-Tech Payment Admin', component: LedgerAccount },
  { path: 'disputes', title: 'Disputes · ALL-Tech Payment Admin', component: Disputes },
  { path: 'disputes/:id', title: 'Dispute · ALL-Tech Payment Admin', component: DisputeDetail },
  { path: 'financial-exceptions', title: 'Financial Exceptions · ALL-Tech Payment Admin', component: FinancialExceptions },
  { path: 'financial-exceptions/:id', title: 'Financial Exception · ALL-Tech Payment Admin', component: FinancialExceptionDetail }
];
