import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { AdminPayoutDto, AdminReconciliationExceptionDto, AdminSettlementDto } from '../../shared/models/payment';
import {
  FinanceService, exceptionActions, ledgerAdjustmentAction, payoutActions, reconciliationRunAction, settlementActions
} from './finance.service';

function settlement(status: string): AdminSettlementDto {
  return {
    id: 's1', merchantId: 'm1', batchReference: 'STL-1', periodStartUtc: '2026-11-01T00:00:00Z', periodEndUtc: '2026-11-07T00:00:00Z',
    grossAmount: 1000, refundDeductions: 0, chargebacks: 0, fees: 10, reserves: 0, adjustments: 0, netAmount: 990,
    includedTransactionCount: 1, currency: 'ETB', status, reconciliationStatus: null, createdAtUtc: '2026-11-08T00:00:00Z'
  };
}

function payout(status: string, hold = false): AdminPayoutDto {
  return {
    id: 'p1', merchantId: 'm1', amount: 5000, currency: 'ETB', status, destinationType: 'bank_account', maskedBeneficiary: null,
    availableBalanceAtValidation: null, providerReference: null, providerResponse: null, requiresComplianceHold: hold,
    holdReason: null, failureReason: null, approvalHistory: [], createdAtUtc: '2026-11-08T00:00:00Z', updatedAtUtc: null
  };
}

function exception(matchStatus: string, exceptionStatus: string | null): AdminReconciliationExceptionDto {
  return {
    id: 'e1', statementId: 'st1', providerTransactionId: 'TB-1', providerAmount: 100, internalAmount: 90, amountDiscrepancy: 10,
    matchStatus, exceptionStatus, discrepancyReason: 'amount', notes: null, assignee: null, createdAtUtc: '2026-11-08T00:00:00Z'
  };
}

const types = (actions: { actionType: string }[]) => actions.map(a => a.actionType);

describe('Financial Operations actions', () => {
  it('offers recalculation only on open settlement batches', () => {
    expect(types(settlementActions(settlement('Calculated')))).toEqual(['settlement.approve', 'settlement.recalculate']);
    expect(types(settlementActions(settlement('Failed')))).toEqual(['settlement.recalculate']);
    expect(types(settlementActions(settlement('Approved')))).toEqual([]);
    expect(types(settlementActions(settlement('PaidOut')))).toEqual([]);
  });

  it('offers a status check only while the payout outcome is unknown', () => {
    expect(types(payoutActions(payout('in_transit')))).toContain('payout.status_inquiry');
    expect(types(payoutActions(payout('unknown')))).toContain('payout.status_inquiry');
    expect(types(payoutActions(payout('paid')))).not.toContain('payout.status_inquiry');
    expect(types(payoutActions(payout('failed')))).not.toContain('payout.status_inquiry');
  });

  it('offers resolution for unresolved, unmatched exceptions only', () => {
    expect(types(exceptionActions(exception('unmatched', 'open')))).toEqual(['financial_exception.resolve']);
    expect(types(exceptionActions(exception('disputed', 'escalated')))).toEqual(['financial_exception.resolve']);
    expect(exceptionActions(exception('unmatched', 'resolved'))).toEqual([]);
    expect(exceptionActions(exception('matched', null))).toEqual([]);
  });
});

describe('FinanceService.requestApproval', () => {
  let service: FinanceService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(FinanceService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('sends the resolution note as both reason and notes', () => {
    service.requestApproval(exceptionActions(exception('unmatched', 'open'))[0], 'Provider re-sent the file').subscribe();
    const req = http.expectOne(r => r.url.endsWith('admin/approvals'));
    const body = req.request.body;
    expect(body.actionType).toBe('financial_exception.resolve');
    expect(body.targetEntityId).toBe('e1');
    expect(JSON.parse(body.proposalJson)).toEqual({ resolution: 'resolved', reason: 'Provider re-sent the file', notes: 'Provider re-sent the file' });
    req.flush({ success: true, data: null });
  });

  it('sends a reconciliation run without a target', () => {
    service.requestApproval(reconciliationRunAction('TELEBIRR', 'ETB'), 'Daily matching').subscribe();
    const req = http.expectOne(r => r.url.endsWith('admin/approvals'));
    expect(req.request.body.targetEntityId).toBeNull();
    expect(JSON.parse(req.request.body.proposalJson)).toEqual({ providerCode: 'TELEBIRR', currency: 'ETB', reason: 'Daily matching' });
    req.flush({ success: true, data: null });
  });

  it('sends a ledger adjustment in the shape Payment expects, with the amount for the policy threshold', () => {
    const action = ledgerAdjustmentAction(
      { debitAccountId: 'a1', creditAccountId: 'a2', amountMinor: 12_500, currency: 'ETB', merchantId: 'm1' }, 'Fees', 'Merchant');
    service.requestApproval(action, 'Correct duplicate fee').subscribe();
    const req = http.expectOne(r => r.url.endsWith('admin/approvals'));
    expect(req.request.body.amountMinor).toBe(12_500);
    expect(req.request.body.riskLevel).toBe('high');
    expect(JSON.parse(req.request.body.proposalJson)).toEqual({
      debitAccountId: 'a1', creditAccountId: 'a2', amount: 12_500, currency: 'ETB', merchantId: 'm1', reason: 'Correct duplicate fee'
    });
    req.flush({ success: true, data: null });
  });
});
