import { AdminMerchantDocumentDto } from '../../shared/models/admin';
import { MerchantDocumentStatus, MerchantKybState, MerchantStatus } from '../../shared/models/merchant';

/**
 * Derives the merchant KYB state from its documents, mirroring the backend
 * computation in MerchantAdminService (admin merchant list `kybState`):
 *  - any rejected document          → RemediationRequired
 *  - all documents verified         → Verified
 *  - some documents still pending   → UnderReview
 *  - no documents but Submitted / UnderReview application → UnderReview
 */
export function deriveKybState(
  documents: readonly Pick<AdminMerchantDocumentDto, 'status'>[],
  merchantStatus: MerchantStatus | null | undefined
): MerchantKybState {
  if (documents.length > 0) {
    if (documents.some(d => d.status === MerchantDocumentStatus.Rejected)) return MerchantKybState.RemediationRequired;
    if (documents.every(d => d.status === MerchantDocumentStatus.Verified)) return MerchantKybState.Verified;
    return MerchantKybState.UnderReview;
  }
  if (merchantStatus === MerchantStatus.Submitted || merchantStatus === MerchantStatus.UnderReview) {
    return MerchantKybState.UnderReview;
  }
  return MerchantKybState.NotSubmitted;
}

/** Message shown when approval is blocked because KYB verification is still in progress. */
export const KYB_UNDER_REVIEW_APPROVAL_MESSAGE =
  'KYB is still under review — verify all merchant documents before approving.';
