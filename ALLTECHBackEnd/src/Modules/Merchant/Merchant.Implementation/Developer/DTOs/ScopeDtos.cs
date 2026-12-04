using AllTech.Shared.Http;
namespace AllTech.Merchants.Implementation.Developer.DTOs;

public sealed record ScopeDto(
    string Code,
    string DisplayName,
    string Description);