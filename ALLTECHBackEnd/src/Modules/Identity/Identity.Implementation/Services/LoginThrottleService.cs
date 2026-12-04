using AllTech.Shared.Http;
using System.Collections.Concurrent;
using AllTech.Shared.Exceptions;
using AllTech.Identity.Implementation.Interfaces;
using AllTech.Shared.Options;

namespace AllTech.Identity.Implementation.Services;

/// <summary>
/// In-memory sliding-window login throttle. Counts failures per normalized email
/// and per client IP so brute-force and distributed attempts are both curtailed.
/// Persistent account lockout still lives on the User row (lockedUntilUtc).
/// </summary>
public sealed class LoginThrottleService(SecurityOptions options) : ILoginThrottleService
{
    private readonly TimeSpan _window = TimeSpan.FromMinutes(Math.Max(options.LockoutMinutes, 1));
    private readonly int _maxAttempts = Math.Max(options.MaxLoginAttempts, 1);
    private readonly ConcurrentDictionary<string, ConcurrentQueue<DateTime>> _failures = new();

    public void Check(string email, string? ipAddress)
    {
        if (IsBlocked(Key("email", email)))
        {
            throw Throttled();
        }

        if (!string.IsNullOrWhiteSpace(ipAddress) && IsBlocked(Key("ip", ipAddress)))
        {
            throw Throttled();
        }
    }

    public void RecordFailure(string email, string? ipAddress)
    {
        Record(Key("email", email));
        if (!string.IsNullOrWhiteSpace(ipAddress))
        {
            Record(Key("ip", ipAddress));
        }
    }

    public void Reset(string email)
    {
        _failures.TryRemove(Key("email", email), out _);
    }

    private bool IsBlocked(string key)
    {
        if (!_failures.TryGetValue(key, out var queue))
        {
            return false;
        }

        lock (queue)
        {
            Prune(queue);
            return queue.Count >= _maxAttempts;
        }
    }

    private void Record(string key)
    {
        var queue = _failures.GetOrAdd(key, static _ => new ConcurrentQueue<DateTime>());
        lock (queue)
        {
            Prune(queue);
            queue.Enqueue(DateTime.UtcNow);
        }
    }

    private void Prune(ConcurrentQueue<DateTime> queue)
    {
        var cutoff = DateTime.UtcNow - _window;
        while (queue.TryPeek(out var first) && first < cutoff)
        {
            queue.TryDequeue(out _);
        }
    }

    private static string Key(string kind, string value) => $"{kind}:{value.ToLowerInvariant()}";

    private static DomainException Throttled()
        => new(429, "auth.rate_limited", "Too many login attempts. Please try again later.");
}