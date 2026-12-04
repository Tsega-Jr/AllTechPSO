using AllTech.Shared.Http;
namespace AllTech.Merchants.Implementation.Developer.DTOs;

public sealed record ApplicationDto(
    Guid Id,
    Guid DeveloperId,
    string Name,
    string Description,
    string Environment,
    string Status,
    DateTime CreatedAtUtc);

public sealed record CreateApplicationRequest(
    Guid DeveloperId,
    string Name,
    string Description,
    string Environment);

public sealed record UpdateApplicationRequest(
    string Name,
    string Description);