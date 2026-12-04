using AllTech.Admin.Infrastructure.Models;
using AllTech.Shared.Http;

namespace AllTech.Admin.Implementation.Approvals.Interfaces;

/// <summary>
/// Applies an approved request inside Admin instead of dispatching it to an owner module.
/// Implementations only mutate tracked entities; <see cref="IApprovalService"/> saves.
/// </summary>
public interface IApprovalEffectApplier
{
    bool Handles(string actionType);

    /// <summary>
    /// Called once the final approval is recorded. Must set <c>approval.ExecutionState</c>
    /// to <c>applied</c> or throw; on throw the service rolls back the applier's changes and
    /// marks the request <c>failed</c>.
    /// </summary>
    Task ApplyAsync(ApprovalRequest approval, Actor approver, CancellationToken ct);

    /// <summary>
    /// Called when a pending request closes without approval.
    /// </summary>
    /// <param name="outcome">rejected | cancelled | expired | changes_requested</param>
    Task RevertAsync(ApprovalRequest approval, string outcome, CancellationToken ct);
}
