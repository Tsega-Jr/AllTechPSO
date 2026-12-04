using AllTech.Admin.Implementation.Approvals.DTOs;
using AllTech.Admin.Infrastructure.Models;
using AllTech.Shared.Http;

namespace AllTech.Admin.Implementation.Approvals.Interfaces;

public interface IApprovalService
{
    Task<ApprovalDto> CreateAsync(CreateApprovalRequest request, Actor actor, CallerContext caller, string? ipAddress, CancellationToken ct);

    /// <summary>
    /// Builds a policy-aware request and adds it to the context without saving, so a caller
    /// can change its own entities and commit both in one SaveChanges.
    /// </summary>
    Task<ApprovalRequest> StageAsync(CreateApprovalRequest request, Actor actor, CallerContext caller, string? ipAddress, CancellationToken ct);

    Task<PagedApprovals> ListAsync(ApprovalFilter filter, Guid currentUserId, CancellationToken ct);
    Task<ApprovalSummaryDto> SummaryAsync(Guid currentUserId, CancellationToken ct);

    /// <summary>Same as <see cref="SummaryAsync(Guid, CancellationToken)"/>, plus how many requests this caller may approve now.</summary>
    Task<ApprovalSummaryDto> SummaryAsync(Guid currentUserId, CallerContext caller, CancellationToken ct);
    Task<ApprovalDto> GetAsync(Guid id, CancellationToken ct);
    Task<ApprovalDto> ApproveAsync(
        Guid id,
        DecideApprovalRequest request,
        Actor actor,
        CallerContext caller,
        string? ipAddress,
        string? authorizationHeader,
        string? correlationId,
        CancellationToken ct);
    Task<ApprovalDto> RejectAsync(Guid id, DecideApprovalRequest request, Actor actor, CallerContext caller, string? ipAddress, CancellationToken ct);
    Task<ApprovalDto> RequestChangesAsync(Guid id, DecideApprovalRequest request, Actor actor, CallerContext caller, string? ipAddress, CancellationToken ct);
    Task<ApprovalDto> CancelAsync(Guid id, Actor actor, CancellationToken ct);
    Task<ApprovalDto> RetryExecutionAsync(Guid id, Actor actor, CancellationToken ct);

    ApprovalDto ToDto(ApprovalRequest entity);
}
