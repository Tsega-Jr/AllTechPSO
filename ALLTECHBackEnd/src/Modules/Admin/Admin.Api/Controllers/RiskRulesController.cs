using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Admin.Implementation.Risk;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;
using P = AllTech.Admin.Api.Security.AdminPermissions;

namespace AllTech.Admin.Api.Controllers;

/// <summary>
/// Risk rules are stored and enforced by Payment (read them from Payment's admin/risk/rules).
/// Admin only raises approvals for changes; this tells the UI whether it may do so yet.
/// Kept under admin/risk-rules because the gateway sends admin/risk/** to Payment.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/admin/risk-rules")]
public class RiskRulesController(RiskRuleOptions options) : BaseApiController
{
    [HttpGet("capabilities")]
    [RequiresPermission(P.PaymentsView, P.PaymentsManage)]
    public ActionResult<ApiResponse<RiskRuleCapabilitiesDto>> Capabilities() =>
        Ok(ApiResponse<RiskRuleCapabilitiesDto>.Ok(new RiskRuleCapabilitiesDto(
            options.PaymentCommandsEnabled,
            RiskRuleProposalValidator.RuleTypes,
            RiskRuleProposalValidator.Actions)));
}

public sealed record RiskRuleCapabilitiesDto(
    bool PaymentCommandsEnabled,
    IReadOnlyList<string> RuleTypes,
    IReadOnlyList<string> Actions);
