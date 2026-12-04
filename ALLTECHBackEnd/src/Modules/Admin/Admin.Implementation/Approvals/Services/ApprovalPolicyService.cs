using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using AllTech.Admin.Implementation.Approvals.DTOs;
using AllTech.Admin.Implementation.Approvals.Interfaces;
using AllTech.Admin.Implementation.Services;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;

namespace AllTech.Admin.Implementation.Approvals.Services;

public interface IApprovalPolicyService
{
    Task<IReadOnlyList<ApprovalPolicyDto>> ListAsync(CancellationToken ct);
    Task<ApprovalPolicyDto> GetAsync(string actionType, CancellationToken ct);
    Task<ApprovalDto> ProposeChangeAsync(string actionType, ProposePolicyChangeRequest request, Actor actor, CallerContext caller, string? ipAddress, string? authorizationHeader, CancellationToken ct);
    Task<ApproverCapacityDto> CheckCapacityAsync(string actionType, string proposerPermission, string approverPermission, int requiredApprovals, bool forbiddenSameRole, long? amountThresholdMinor, string? authorizationHeader, CancellationToken ct);
    Task<IReadOnlyList<WorkflowDto>> ListWorkflowsAsync(CancellationToken ct);
}

public class ApprovalPolicyService(
    AdminDbContext db,
    IApprovalService approvals,
    IApproverCapacityService capacity,
    IEnumerable<IApprovalEffectApplier> appliers) : IApprovalPolicyService
{
    public const string PolicyChangeAction = ApprovalRouting.PolicyChangeAction;

    private static readonly System.Text.RegularExpressions.Regex PermissionCodePattern =
        new(@"^[a-z][a-z0-9_]*(\.[A-Za-z0-9_]+)+$", System.Text.RegularExpressions.RegexOptions.Compiled);

    private readonly IApprovalEffectApplier[] _appliers = appliers.ToArray();

    public async Task<IReadOnlyList<ApprovalPolicyDto>> ListAsync(CancellationToken ct)
    {
        var policies = await db.ApprovalPolicies.AsNoTracking().OrderBy(p => p.ActionType).ToListAsync(ct);
        var pending = await PendingChangesAsync(ct);
        return policies.Select(p => ToDto(p, pending.GetValueOrDefault(p.ActionType))).ToList();
    }

    public async Task<ApprovalPolicyDto> GetAsync(string actionType, CancellationToken ct)
    {
        var policy = await db.ApprovalPolicies.AsNoTracking().FirstOrDefaultAsync(p => p.ActionType == actionType, ct)
            ?? throw new DomainException(404, "approval_policy.not_found", $"No approval policy exists for '{actionType}'.");
        var pending = await PendingChangesAsync(ct);
        return ToDto(policy, pending.GetValueOrDefault(policy.ActionType));
    }

    public async Task<ApprovalDto> ProposeChangeAsync(
        string actionType, ProposePolicyChangeRequest request, Actor actor, CallerContext caller, string? ipAddress,
        string? authorizationHeader, CancellationToken ct)
    {
        if (ApprovalRouting.IsFrozen(actionType))
            throw new DomainException(409, "approval_policy.frozen",
                "This policy belongs to Merchant Configuration, which is on hold. It cannot be changed yet.");

        var policy = await db.ApprovalPolicies.AsNoTracking().FirstOrDefaultAsync(p => p.ActionType == actionType, ct)
            ?? throw new DomainException(404, "approval_policy.not_found", $"No approval policy exists for '{actionType}'.");

        if (policy.RowVersion != request.RowVersion)
            throw new DomainException(409, "approval_policy.conflict", "The policy was changed by someone else. Reload and try again.");

        var pending = await PendingChangesAsync(ct);
        if (pending.ContainsKey(actionType))
            throw new DomainException(409, "approval_policy.change_pending",
                "A change to this policy is already waiting for approval.");

        // Shape first (cheap, clear message); catalog membership and approver capacity are
        // checked against Identity below.
        foreach (var (field, code) in new[] { ("proposer", request.ProposerPermission), ("approver", request.ApproverPermission) })
        {
            if (!PermissionCodePattern.IsMatch(code?.Trim() ?? ""))
                throw new DomainException(400, "approval_policy.invalid_permission",
                    $"'{code}' is not a valid {field} permission code (expected something like 'settlement.manage').");
        }

        // Maker-checker: every policy needs at least one approver other than the requester.
        if (request.RequiredApprovals < 1)
            throw new DomainException(400, "approval_policy.min_one_approver",
                "Every maker-checker policy needs at least 1 approver.");

        // An inactive policy falls back to one approval from anyone else, so who holds the
        // codes doesn't decide whether its requests can complete.
        if (request.IsActive)
        {
            var check = await capacity.CheckAsync(
                request.ProposerPermission, request.ApproverPermission, request.RequiredApprovals,
                request.ForbiddenSameRole, request.AmountThresholdMinor, authorizationHeader, ct);

            var detail = string.Join(" ", check.Messages);
            switch (check.Verdict)
            {
                case ApproverCapacityDto.UnknownPermission:
                    throw new DomainException(400, "approval_policy.unknown_permission", detail);
                case ApproverCapacityDto.Blocked:
                    throw new DomainException(400, "approval_policy.not_enough_approvers", detail);
                case ApproverCapacityDto.Unverified:
                    throw new DomainException(503, "approval_policy.capacity_unverified", detail);
                case ApproverCapacityDto.Forbidden:
                    throw new DomainException(403, "approval_policy.capacity_forbidden", detail);
            }
        }

        var proposal = new PolicyChangeProposal(
            actionType, policy.RowVersion,
            request.ProposerPermission.Trim(), request.ApproverPermission.Trim(),
            request.RequiredApprovals, request.AmountThresholdMinor, request.ExpiryHours,
            request.StepUpRequired, request.ForbiddenSameRole, request.IsActive);

        var current = new PolicyChangeProposal(
            actionType, policy.RowVersion,
            policy.ProposerPermission, policy.ApproverPermission,
            policy.RequiredApprovals, policy.AmountThresholdMinor, policy.ExpiryHours,
            policy.StepUpRequired, policy.ForbiddenSameRole, policy.IsActive);

        if (proposal with { BasedOnRowVersion = 0 } == current with { BasedOnRowVersion = 0 })
            throw new DomainException(400, "approval_policy.no_change", "The proposal is identical to the current policy.");

        var staged = await approvals.StageAsync(new CreateApprovalRequest(
            PolicyChangeAction, "admin", "ApprovalPolicy", null,
            JsonSerializer.Serialize(proposal, PolicyChangeProposal.Json),
            JsonSerializer.Serialize(current, PolicyChangeProposal.Json),
            request.Reason.Trim(), RiskLevel: "high"), actor, caller, ipAddress, ct);

        await db.SaveChangesAsync(ct);
        return approvals.ToDto(staged);
    }

    public async Task<ApproverCapacityDto> CheckCapacityAsync(
        string actionType, string proposerPermission, string approverPermission, int requiredApprovals,
        bool forbiddenSameRole, long? amountThresholdMinor, string? authorizationHeader, CancellationToken ct)
    {
        if (!await db.ApprovalPolicies.AsNoTracking().AnyAsync(p => p.ActionType == actionType, ct))
            throw new DomainException(404, "approval_policy.not_found", $"No approval policy exists for '{actionType}'.");

        return await capacity.CheckAsync(proposerPermission, approverPermission, requiredApprovals,
            forbiddenSameRole, amountThresholdMinor, authorizationHeader, ct);
    }

    public async Task<IReadOnlyList<WorkflowDto>> ListWorkflowsAsync(CancellationToken ct)
    {
        var policies = await db.ApprovalPolicies.AsNoTracking().OrderBy(p => p.TargetModule).ThenBy(p => p.ActionType).ToListAsync(ct);
        return policies.Select(BuildWorkflow).ToList();
    }

    private WorkflowDto BuildWorkflow(ApprovalPolicy p)
    {
        var local = !ApprovalRouting.IsFrozen(p.ActionType) && _appliers.Any(a => a.Handles(p.ActionType));
        var mode = ApprovalRouting.Mode(p.ActionType, local);
        var module = p.TargetModule ?? "admin";
        var endpoint = ApprovalRouting.Endpoint(p.ActionType, module, null, local);
        var owner = mode == ApprovalRouting.AdminLocal ? "Admin" : $"{Capitalize(module)}.Api";

        var required = Math.Max(1, p.RequiredApprovals);

        var threshold = p.AmountThresholdMinor is { } t
            ? $"Above {t:N0} minor units a second approval is required"
            : "No amount threshold";

        var approval = $"{required} approval{(required == 1 ? "" : "s")}, never the requester"
              + (p.ForbiddenSameRole ? ", approver must hold a different role" : "");

        var execution = mode switch
        {
            ApprovalRouting.AdminLocal => "Applied inside Admin in the same step as the final approval",
            ApprovalRouting.OwnerSync  => $"Called synchronously: {endpoint}",
            _                          => $"Delivered by the outbox with retries: {endpoint}"
        };

        return new WorkflowDto(
            p.ActionType,
            p.DisplayName ?? p.ActionType,
            module,
            mode,
            endpoint,
            p.IsActive,
            new[]
            {
                new WorkflowStepDto("Request created", p.ProposerPermission, "Requester holds the proposer permission", "request"),
                new WorkflowStepDto("Policy check", "System", $"{threshold}; expires after {p.ExpiryHours} h", "policy"),
                new WorkflowStepDto("Approval", p.ApproverPermission, approval + (p.StepUpRequired ? " (step-up flagged)" : ""), "approval"),
                new WorkflowStepDto("Execution", owner, execution, "execution"),
                new WorkflowStepDto("Completed", "System", "Applied, failed or rejected by the owner is recorded", "completed"),
            });
    }

    private async Task<Dictionary<string, Guid>> PendingChangesAsync(CancellationToken ct)
    {
        var pending = await db.ApprovalRequests.AsNoTracking()
            .Where(a => a.ActionType == PolicyChangeAction && a.Status == "pending")
            .Select(a => new { a.Id, a.ProposalJson })
            .ToListAsync(ct);

        var map = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in pending)
        {
            var proposal = PolicyChangeProposal.TryRead(row.ProposalJson);
            if (proposal is not null) map[proposal.ActionType] = row.Id;
        }
        return map;
    }

    private static ApprovalPolicyDto ToDto(ApprovalPolicy p, Guid pendingChange) => new(
        p.ActionType, p.DisplayName, p.TargetModule, p.Description,
        p.ProposerPermission, p.ApproverPermission, p.RequiredApprovals, p.AmountThresholdMinor,
        p.ExpiryHours, p.StepUpRequired, p.ForbiddenSameRole, p.IsActive,
        p.UpdatedAtUtc, p.UpdatedBy, p.RowVersion,
        pendingChange == Guid.Empty ? null : pendingChange);

    private static string Capitalize(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s[1..];
}

/// <summary>JSON payload stored on an approval.policy.change request.</summary>
public sealed record PolicyChangeProposal(
    string ActionType,
    int BasedOnRowVersion,
    string ProposerPermission,
    string ApproverPermission,
    int RequiredApprovals,
    long? AmountThresholdMinor,
    int ExpiryHours,
    bool StepUpRequired,
    bool ForbiddenSameRole,
    bool IsActive)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static PolicyChangeProposal? TryRead(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<PolicyChangeProposal>(json, Json); }
        catch (JsonException) { return null; }
    }
}

/// <summary>Writes an approved policy change into ApprovalPolicies.</summary>
public class ApprovalPolicyChangeApplier(AdminDbContext db, IAdminAuditWriter audit) : IApprovalEffectApplier
{
    public bool Handles(string actionType) => actionType == ApprovalPolicyService.PolicyChangeAction;

    public async Task ApplyAsync(ApprovalRequest approval, Actor approver, CancellationToken ct)
    {
        var proposal = PolicyChangeProposal.TryRead(approval.ProposalJson)
            ?? throw new InvalidOperationException("The policy change payload could not be read.");

        // A change submitted before the maker-checker minimum must not bring 0 back.
        if (proposal.RequiredApprovals < 1)
            throw new InvalidOperationException("Every maker-checker policy needs at least 1 approver. Submit a new change.");

        if (ApprovalRouting.IsFrozen(proposal.ActionType))
            throw new InvalidOperationException("This policy is frozen and cannot be changed.");

        var policy = await db.ApprovalPolicies.FirstOrDefaultAsync(p => p.ActionType == proposal.ActionType, ct)
            ?? throw new InvalidOperationException($"Policy '{proposal.ActionType}' no longer exists.");

        if (policy.RowVersion != proposal.BasedOnRowVersion)
            throw new InvalidOperationException("The policy changed after this request was made. Submit a new change.");

        var before = new
        {
            policy.ProposerPermission, policy.ApproverPermission, policy.RequiredApprovals,
            policy.AmountThresholdMinor, policy.ExpiryHours, policy.StepUpRequired,
            policy.ForbiddenSameRole, policy.IsActive
        };

        policy.ProposerPermission   = proposal.ProposerPermission;
        policy.ApproverPermission   = proposal.ApproverPermission;
        policy.RequiredApprovals    = proposal.RequiredApprovals;
        policy.AmountThresholdMinor = proposal.AmountThresholdMinor;
        policy.ExpiryHours          = proposal.ExpiryHours;
        policy.StepUpRequired       = proposal.StepUpRequired;
        policy.ForbiddenSameRole    = proposal.ForbiddenSameRole;
        policy.IsActive             = proposal.IsActive;
        policy.UpdatedBy            = approval.RequestedBy;
        policy.UpdatedAtUtc         = DateTime.UtcNow;
        policy.RowVersion++;

        approval.ExecutionState = "applied";
        audit.Record("approval.policy.update", approver.UserId, approver.Email, "ApprovalPolicy", policy.ActionType,
            approval.Reason, before, proposal, approval.Id);
    }

    public Task RevertAsync(ApprovalRequest approval, string outcome, CancellationToken ct) => Task.CompletedTask;
}
