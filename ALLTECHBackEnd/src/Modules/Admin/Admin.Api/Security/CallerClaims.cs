using System.Security.Claims;
using AllTech.Admin.Implementation.Approvals.DTOs;
using AllTech.Shared.Authorization;

namespace AllTech.Admin.Api.Security;

public static class CallerClaims
{
    /// <summary>
    /// Roles and permissions carried in the caller's JWT. Controllers should use
    /// <see cref="CallerAsync"/>, which switches to Identity's live data on writes.
    /// </summary>
    public static CallerContext ToCaller(this ClaimsPrincipal user) => new(
        user.FindAll(ClaimTypes.Role).Select(c => c.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
        user.FindAll(PermissionClaimHelper.ClaimType).Select(c => c.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());

    /// <summary>
    /// The caller's roles and permissions for approval-policy checks: token claims on reads,
    /// Identity's live access on writes (shared with the endpoint permission check).
    /// </summary>
    public static async Task<CallerContext> CallerAsync(this HttpContext http, CancellationToken ct)
    {
        var access = await http.RequestServices.GetRequiredService<ICallerAccessResolver>().ResolveAsync(ct);
        return access.Status == AllTech.Admin.Implementation.HttpClients.IdentityAccessStatus.Ok
            ? access.ToCallerContext()
            : CallerContext.Empty;
    }
}

/// <summary>
/// Endpoint-level permission sets. Identity does not yet seed the admin.approval.* or fee_*
/// codes, so each set also accepts an existing code. The approval policy decides who may
/// actually approve a given action.
/// </summary>
public static class AdminPermissions
{
    // Approvals & workflows
    public const string ApprovalRead = "admin.approval.read";
    public const string ApprovalDecide = "admin.approval.decide";
    public const string ConfigView = "configuration.view";
    public const string ConfigEdit = "configuration.edit";
    public const string ConfigApprove = "configuration.approve";
    public const string MerchantsView = "merchants.view";
    public const string MerchantsApprove = "merchants.approve";

    // Payment staff (Identity's Finance role). Their approval policies decide what they may
    // request or approve; these only let them reach the approval endpoints.
    public const string PaymentsView = "payments.view";
    public const string PaymentsRefund = "payments.refund";
    public const string PaymentsManage = "payments.manage";
    public const string SettlementView = "settlement.view";
    public const string SettlementManage = "settlement.manage";

    // Fees
    public const string FeePlansView = "fee_plans.view";
    public const string FeePlansEdit = "fee_plans.edit";
    public const string FeePlansSubmit = "fee_plans.submit";
    public const string FeeAssignmentsView = "fee_assignments.view";
    public const string FeeOverridesManage = "fee_overrides.manage";
    public const string ProviderFeesManage = "provider_fees.manage";
}
