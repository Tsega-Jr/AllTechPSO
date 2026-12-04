import { MerchantStatus } from '../../shared/models/merchant';

/*
 * Onboarding decision guards. They mirror the state-machine checks in the Merchant backend
 * (MerchantAdminService: StartReviewAsync / RequestInformationAsync / ApproveApplicationAsync /
 * RejectApplicationAsync). Keep them in sync so the portal never hides a transition the API
 * allows, nor offers one it refuses.
 *
 * Deliberate exceptions (the backend is looser):
 *  - Approve is not offered on Draft (the merchant never submitted).
 *  - Approve / Reject are not offered on Restricted or Suspended; those use Reinstate / Close.
 */

type Status = MerchantStatus | null | undefined;

/** Backend: Submitted | Remediation | Rejected → UnderReview. */
export function canStartReview(status: Status): boolean {
  return status === MerchantStatus.Submitted
    || status === MerchantStatus.Remediation
    || status === MerchantStatus.Rejected;
}

/** Backend: UnderReview | Rejected → Remediation. */
export function canRequestInformation(status: Status): boolean {
  return status === MerchantStatus.UnderReview
    || status === MerchantStatus.Rejected;
}

/** Backend refuses Active | Closed, plus the required-documents gate. */
export function canApproveApplication(status: Status): boolean {
  return status === MerchantStatus.Submitted
    || status === MerchantStatus.UnderReview
    || status === MerchantStatus.Remediation
    || status === MerchantStatus.Rejected;
}

/** Backend refuses Approved | Active | Closed | Rejected. */
export function canRejectApplication(status: Status): boolean {
  return status === MerchantStatus.Draft
    || status === MerchantStatus.Submitted
    || status === MerchantStatus.UnderReview
    || status === MerchantStatus.Remediation;
}

/** True when any onboarding decision is available for this status. */
export function hasOnboardingDecision(status: Status): boolean {
  return canStartReview(status)
    || canRequestInformation(status)
    || canApproveApplication(status)
    || canRejectApplication(status);
}

/** A previously rejected merchant being reviewed or approved again. */
export function isReapproval(status: Status): boolean {
  return status === MerchantStatus.Rejected;
}

/** The approve endpoint requires a reason; used when the reviewer leaves the note empty. */
export function defaultApprovalReason(status: Status): string {
  return isReapproval(status)
    ? 'Compliance re-approved merchant application after previous rejection.'
    : 'Compliance and KYB verification approved.';
}
