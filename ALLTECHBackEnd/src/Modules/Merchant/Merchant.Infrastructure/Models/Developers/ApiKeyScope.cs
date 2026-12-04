using AllTech.Shared.Models;
namespace AllTech.Merchants.Infrastructure.Models.Developers;

public class ApiKeyScope : BaseEntity
{
    public Guid ApiKeyId { get; set; }
    public Guid ApiScopeId { get; set; }
}