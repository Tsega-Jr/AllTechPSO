import { MerchantStatus } from '../../shared/models/merchant';
import {
  canApproveApplication,
  canRejectApplication,
  canRequestInformation,
  canStartReview,
  defaultApprovalReason,
  hasOnboardingDecision,
  isReapproval
} from './merchant-transitions';

/** Expected availability per status; mirrors the Merchant backend guards (see merchant-transitions.ts). */
const MATRIX: Record<MerchantStatus, { start: boolean; info: boolean; approve: boolean; reject: boolean }> = {
  [MerchantStatus.Draft]:       { start: false, info: false, approve: false, reject: true },
  [MerchantStatus.Submitted]:   { start: true,  info: false, approve: true,  reject: true },
  [MerchantStatus.UnderReview]: { start: false, info: true,  approve: true,  reject: true },
  [MerchantStatus.Remediation]: { start: true,  info: false, approve: true,  reject: true },
  [MerchantStatus.Approved]:    { start: false, info: false, approve: false, reject: false },
  [MerchantStatus.Active]:      { start: false, info: false, approve: false, reject: false },
  [MerchantStatus.Restricted]:  { start: false, info: false, approve: false, reject: false },
  [MerchantStatus.Suspended]:   { start: false, info: false, approve: false, reject: false },
  [MerchantStatus.Rejected]:    { start: true,  info: true,  approve: true,  reject: false },
  [MerchantStatus.Closed]:      { start: false, info: false, approve: false, reject: false }
};

describe('merchant onboarding transitions', () => {
  it('covers every MerchantStatus value', () => {
    expect(Object.keys(MATRIX).sort()).toEqual(Object.values(MerchantStatus).map(String).sort());
  });

  for (const status of Object.values(MerchantStatus)) {
    const expected = MATRIX[status];
    it(`matches the backend state machine for ${status}`, () => {
      expect(canStartReview(status)).withContext('start review').toBe(expected.start);
      expect(canRequestInformation(status)).withContext('request information').toBe(expected.info);
      expect(canApproveApplication(status)).withContext('approve').toBe(expected.approve);
      expect(canRejectApplication(status)).withContext('reject').toBe(expected.reject);
      expect(hasOnboardingDecision(status)).withContext('any decision')
        .toBe(expected.start || expected.info || expected.approve || expected.reject);
    });
  }

  it('returns false for a missing status', () => {
    expect(canStartReview(null)).toBeFalse();
    expect(canApproveApplication(undefined)).toBeFalse();
    expect(hasOnboardingDecision(null)).toBeFalse();
  });

  it('treats only Rejected as a re-approval and uses the re-approval default reason', () => {
    expect(isReapproval(MerchantStatus.Rejected)).toBeTrue();
    expect(isReapproval(MerchantStatus.UnderReview)).toBeFalse();
    expect(defaultApprovalReason(MerchantStatus.Rejected))
      .toBe('Compliance re-approved merchant application after previous rejection.');
    expect(defaultApprovalReason(MerchantStatus.UnderReview))
      .toBe('Compliance and KYB verification approved.');
  });
});
