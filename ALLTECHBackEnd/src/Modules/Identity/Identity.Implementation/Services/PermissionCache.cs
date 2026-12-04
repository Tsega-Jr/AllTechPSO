using System.Security.Claims;
using Microsoft.Extensions.Caching.Memory;
using AllTech.Identity.Infrastructure.DataContexts;
using AllTech.Shared.Authorization;

namespace AllTech.Identity.Implementation.Services;

/// <summary>
/// Resolves and caches a user's effective permission codes. Backs the dynamic
/// <see cref="ICurrentPermissionProvider"/> used by [RequiresPermission], so
/// permission grants/revocations apply on the next request without re-login.
/// </summary>
public interface IPermissionCache
{
    Task<IReadOnlySet<string>> GetUserPermissionsAsync(Guid userId, CancellationToken ct = default);
    void InvalidateUser(Guid userId);
    void InvalidateAll();
}

/// <summary>
/// Process-wide storage and generation stamp for permission snapshots. The stamp is
/// bumped whenever the permission catalog or any role definition changes and
/// invalidates every cached user snapshot immediately.
/// </summary>
public sealed class PermissionCacheState(IMemoryCache cache)
{
    private int _version;

    public int Version => Volatile.Read(ref _version);

    public void Bump() => Interlocked.Increment(ref _version);

    public bool TryGet(string key, out IReadOnlySet<string>? value) => cache.TryGetValue(key, out value);

    public void Set(string key, IReadOnlySet<string> value) =>
        cache.Set(key, value, TimeSpan.FromSeconds(60));

    public void Remove(string key) => cache.Remove(key);
}

public sealed class PermissionCache(PermissionCacheState state, IdentityDbContext db)
    : IPermissionCache, ICurrentPermissionProvider
{
    private static string Key(Guid userId, int version) => $"identity:permissions:v{version}:{userId}";

    public async Task<IReadOnlySet<string>> GetUserPermissionsAsync(Guid userId, CancellationToken ct = default)
    {
        var version = state.Version;
        var key = Key(userId, version);
        if (state.TryGet(key, out var cached) && cached is not null)
        {
            return cached;
        }

        var (_, permissions) = await UserAccessResolver.ResolveAsync(db, userId, ct);
        var snapshot = permissions.ToHashSet(StringComparer.OrdinalIgnoreCase);
        state.Set(key, snapshot);
        return snapshot;
    }

    public void InvalidateUser(Guid userId)
    {
        var version = state.Version;
        state.Remove(Key(userId, version - 1));
        state.Remove(Key(userId, version));
        state.Remove(Key(userId, version + 1));
    }

    public void InvalidateAll() => state.Bump();

    public async Task<IReadOnlySet<string>> GetPermissionsAsync(ClaimsPrincipal principal, CancellationToken ct = default)
    {
        var subject = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(subject, out var userId))
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        return await GetUserPermissionsAsync(userId, ct);
    }
}