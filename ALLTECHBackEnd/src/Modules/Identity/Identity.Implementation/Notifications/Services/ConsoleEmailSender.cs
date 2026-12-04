using AllTech.Shared.Http;
using AllTech.Identity.Implementation.Notifications.Interfaces;

namespace AllTech.Identity.Implementation.Notifications.Services;

/// <summary>
/// Development-only delivery: prints the e-mail (including password-reset links)
/// to the host console. Swapped for a real SMTP/transactional e-mail provider in production.
/// </summary>
public sealed class ConsoleEmailSender : IEmailSender
{
    public Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default)
    {
        Console.WriteLine();
        Console.WriteLine("[AllTech email (development delivery)]");
        Console.WriteLine($"To: {to}");
        Console.WriteLine($"Subject: {subject}");
        Console.WriteLine(htmlBody);
        Console.WriteLine("-----");
        return Task.CompletedTask;
    }
}