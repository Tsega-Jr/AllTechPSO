using AllTech.Shared.Http;
namespace AllTech.Identity.Implementation.Interfaces;

public interface ILoginThrottleService
{
    /// <summary>Throws a 429 DomainException when the email or IP is currently throttled.</summary>
    void Check(string email, string? ipAddress);

    void RecordFailure(string email, string? ipAddress);

    void Reset(string email);
}