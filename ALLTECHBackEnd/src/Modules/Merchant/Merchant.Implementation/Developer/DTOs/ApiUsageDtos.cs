using AllTech.Shared.Http;
namespace AllTech.Merchants.Implementation.Developer.DTOs;

public sealed record ApiUsageDto(
    Guid ApiKeyId,
    string Endpoint,
    int Requests,
    decimal Cost,
    DateTime WindowStartUtc);