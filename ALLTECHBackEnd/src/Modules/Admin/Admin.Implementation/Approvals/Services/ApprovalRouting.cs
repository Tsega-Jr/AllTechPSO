namespace AllTech.Admin.Implementation.Approvals.Services;

/// <summary>
/// Where an approved action is executed. Shared by the approval engine, the execution
/// history and the workflow definitions so all three describe the same route.
/// </summary>
public static class ApprovalRouting
{
    public const string OwnerDispatch = "owner_dispatch";
    public const string OwnerSync = "owner_sync";
    public const string AdminLocal = "admin_local";

    /// <summary>Frozen with Merchant Configuration: keep its legacy behaviour untouched.</summary>
    public const string FrozenLimitIncrease = "merchant.settings.increase_limit";

    public static readonly HashSet<string> MerchantKybApproveActions = new(StringComparer.OrdinalIgnoreCase)
    {
        "merchant.application.approve",
        "merchant.activate"
    };

    public static bool IsMerchantKybApprove(string actionType) => MerchantKybApproveActions.Contains(actionType);

    public static bool IsFrozen(string actionType) =>
        actionType.Equals(FrozenLimitIncrease, StringComparison.OrdinalIgnoreCase);

    public static string Mode(string actionType, bool handledLocally)
    {
        if (IsMerchantKybApprove(actionType)) return OwnerSync;
        if (handledLocally || IsFrozen(actionType)) return AdminLocal;
        return OwnerDispatch;
    }

    /// <summary>Changing an approval policy is always reviewed by a second person.</summary>
    public const string PolicyChangeAction = "approval.policy.change";

    public static string? Endpoint(string actionType, string targetModule, Guid? targetEntityId, bool handledLocally)
        => Mode(actionType, handledLocally) == AdminLocal ? null : BuildEndpoint(actionType, targetModule, targetEntityId);

    public static string BuildEndpoint(string actionType, string targetModule, Guid? targetEntityId)
    {
        var id = targetEntityId?.ToString() ?? "unknown";
        return actionType switch
        {
            "merchant.application.approve"       => $"api/v1/admin/merchants/{id}/approve",
            "merchant.activate"                  => $"api/v1/admin/merchants/{id}/approve",
            "merchant.reinstate"                 => $"/internal/v1/merchants/{id}/status",
            "merchant.suspend"                   => $"/internal/v1/merchants/{id}/status",
            "merchant.settings.increase_limit"   => $"/internal/v1/merchants/{id}/settings",
            "merchant.settlement_account.change" => $"/internal/v1/merchants/{id}/settlement-account",
            "provider.config.live_change"        => $"/internal/v1/providers/{id}/configuration",
            "provider.availability.change"       => $"/internal/v1/providers/{id}/availability",
            "routing.rule.publish"               => $"/internal/v1/routing-rules/{id}/publish",
            "fee.plan.activate"                  => $"/internal/v1/fee-plans/{id}/activate",
            "refund.approve"                     => $"/internal/v1/refunds/{id}/approve",
            "settlement.approve"                 => $"/internal/v1/settlements/{id}/approve",
            "ledger.adjustment.post"             => "/internal/v1/ledger/adjustments",
            "payout.hold"                        => $"/internal/v1/payouts/{id}/hold",
            "payout.release"                     => $"/internal/v1/payouts/{id}/release",
            "payout.retry"                       => $"/internal/v1/payouts/{id}/retry",
            "payout.status_inquiry"              => $"/internal/v1/payouts/{id}/status-inquiry",
            "settlement.recalculate"             => $"/internal/v1/settlements/{id}/recalculate",
            "reconciliation.run"                 => "/internal/v1/reconciliation/runs",
            "financial_exception.resolve"        => $"/internal/v1/financial-exceptions/{id}/resolve",
            // Risk rules live in Payment; these endpoints are the agreed contract (see RiskRuleProposalValidator).
            "risk.rule.create"                   => "/internal/v1/risk/rules",
            "risk.rule.update"                   => $"/internal/v1/risk/rules/{id}/update",
            "risk.rule.status_change"            => $"/internal/v1/risk/rules/{id}/status",
            _                                   => $"/internal/v1/{targetModule}/{id}/action"
        };
    }
}
