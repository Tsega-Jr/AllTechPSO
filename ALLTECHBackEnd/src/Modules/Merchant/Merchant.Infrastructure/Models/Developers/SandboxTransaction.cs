using AllTech.Merchants.Infrastructure.Enums.Developers;

using AllTech.Shared.Models;
namespace AllTech.Merchants.Infrastructure.Models.Developers;

public class SandboxTransaction : BaseEntity
{
    public Guid SandboxAccountId { get; set; }
    public Guid ApplicationId { get; set; }
    public string Reference { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "ETB";
    public string PaymentMethod { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public SandboxTestScenario Scenario { get; set; } = SandboxTestScenario.Success;
    public string ResultStatus { get; set; } = string.Empty;
}