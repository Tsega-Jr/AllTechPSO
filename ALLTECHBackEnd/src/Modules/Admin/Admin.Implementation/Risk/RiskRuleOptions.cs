namespace AllTech.Admin.Implementation.Risk;

/// <summary>
/// Settings for Admin's risk-rule approvals. Risk rules live in Payment; Admin only raises
/// approvals that the outbox delivers to Payment's <c>/internal/v1/risk/rules</c> endpoints.
/// </summary>
public sealed class RiskRuleOptions
{
    public const string SectionName = "RiskRules";

    /// <summary>
    /// Turn on once Payment ships its internal risk-rule endpoints. While off, new risk-rule
    /// proposals are refused: an approved change sent to a missing endpoint would come back
    /// 404, be marked refused by the owner, and could not be retried.
    /// </summary>
    public bool PaymentCommandsEnabled { get; set; }
}
