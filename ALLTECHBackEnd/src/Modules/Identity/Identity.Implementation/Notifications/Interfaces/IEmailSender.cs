using AllTech.Shared.Http;
namespace AllTech.Identity.Implementation.Notifications.Interfaces;

/// <summary>
/// Minimal e-mail delivery abstraction used by the self-service password reset.
/// Production deployments should replace the console implementation with an SMTP/API provider.
/// </summary>
public interface IEmailSender
{
    Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default);
}