using AllTech.Payments.Implementation.DTOs;

namespace AllTech.Payments.Implementation.Interfaces;

public interface IAdminPaymentCommandService
{
    Task<AdminRefundDto> ApproveRefundAsync(Guid id, AdminRefundDecisionRequest request, string? actor, CancellationToken ct = default);
    Task<AdminRefundDto> RejectRefundAsync(Guid id, AdminRefundDecisionRequest request, string? actor, CancellationToken ct = default);
    Task<AdminRefundDto> HoldRefundAsync(Guid id, AdminRefundDecisionRequest request, string? actor, CancellationToken ct = default);

    Task<AdminPayoutDto> HoldPayoutAsync(Guid id, AdminPayoutHoldRequest request, string? actor, CancellationToken ct = default);
    Task<AdminPayoutDto> ReleasePayoutAsync(Guid id, AdminReasonRequest request, string? actor, CancellationToken ct = default);
    Task<AdminPayoutDto> ApprovePayoutAsync(Guid id, AdminReasonRequest request, string? actor, CancellationToken ct = default);
    Task<AdminPayoutDto> RejectPayoutAsync(Guid id, AdminReasonRequest request, string? actor, CancellationToken ct = default);
    Task<AdminPayoutDto> RetryPayoutAsync(Guid id, AdminPayoutRetryRequest request, string? actor, CancellationToken ct = default);
    Task<AdminPayoutDto> InquirePayoutStatusAsync(Guid id, CancellationToken ct = default);

    Task<AdminSettlementDto> RecalculateSettlementAsync(Guid id, AdminSettlementRecalculationRequest request, string? actor, CancellationToken ct = default);
    Task<AdminSettlementDto> HoldSettlementAsync(Guid id, AdminReasonRequest request, string? actor, CancellationToken ct = default);
    Task<AdminSettlementDto> ApproveSettlementAsync(Guid id, AdminReasonRequest request, string? actor, CancellationToken ct = default);

    Task<AdminLedgerEntryDto> PostLedgerAdjustmentAsync(AdminLedgerAdjustmentRequest request, string? actor, CancellationToken ct = default);

    Task<AdminReconciliationRunDto> StartReconciliationRunAsync(AdminReconciliationRunRequest request, string? actor, CancellationToken ct = default);
    Task<AdminReconciliationExceptionDto> ResolveReconciliationExceptionAsync(Guid id, AdminExceptionResolutionRequest request, string? actor, CancellationToken ct = default);

    Task<AdminFinancialExceptionDto> AssignFinancialExceptionAsync(Guid id, AdminExceptionAssignmentRequest request, string? actor, CancellationToken ct = default);
    Task<AdminFinancialExceptionDto> ResolveFinancialExceptionAsync(Guid id, AdminExceptionResolutionRequest request, string? actor, CancellationToken ct = default);
    Task<AdminFinancialExceptionDto> EscalateFinancialExceptionAsync(Guid id, AdminExceptionResolutionRequest request, string? actor, CancellationToken ct = default);

    Task<AdminRoutingRuleDto> PublishRoutingRuleAsync(Guid id, AdminReasonRequest request, string? actor, CancellationToken ct = default);
    Task<AdminProviderIntegrationDto> SetProviderAvailabilityAsync(Guid id, AdminProviderAvailabilityRequest request, string? actor, CancellationToken ct = default);
    Task<AdminProviderIntegrationDto> SetProviderConfigurationAsync(Guid id, AdminProviderConfigurationRequest request, string? actor, CancellationToken ct = default);
    Task<AdminCommandResultDto> RecordRiskDecisionAsync(AdminRiskDecisionRequest request, string? actor, CancellationToken ct = default);
}
