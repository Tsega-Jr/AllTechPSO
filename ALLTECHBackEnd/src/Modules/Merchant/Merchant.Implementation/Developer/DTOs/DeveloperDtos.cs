using System.ComponentModel.DataAnnotations;
using AllTech.Shared.Http;
namespace AllTech.Merchants.Implementation.Developer.DTOs;

public sealed record DeveloperDto(
    Guid Id,
    string FullName,
    string Email,
    string Company,
    string Status,
    DateTime CreatedAtUtc);

public sealed record RegisterDeveloperRequest(
    string FullName,
    string Email,
    string Company,
    [param: DataType(DataType.Password), StringLength(512)] string Password)
{
    public override string ToString() =>
        $"RegisterDeveloperRequest {{ FullName = {FullName}, Email = {Email}, Company = {Company}, Password = [REDACTED] }}";
}

public sealed record UpdateDeveloperProfileRequest(
    string FullName,
    string Company);