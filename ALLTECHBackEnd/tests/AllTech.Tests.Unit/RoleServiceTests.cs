using Microsoft.EntityFrameworkCore;
using AllTech.Identity.Implementation.DTOs;
using AllTech.Identity.Implementation.Interfaces;
using AllTech.Identity.Implementation.Services;
using AllTech.Identity.Infrastructure.DataContexts;
using AllTech.Shared.Http;

namespace AllTech.Tests.Unit;

public class RoleServiceTests
{
    [Fact]
    public async Task CreateAsync_GeneratesUniqueCodesForRolesWithCollidingSlugs()
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new IdentityDbContext(options);
        var service = new RoleService(db, new FakeAuditService(), new FakePermissionCache());
        var actor = new Actor(Guid.NewGuid(), "admin@example.com");

        var first = await service.CreateAsync(
            actor,
            new CreateRoleRequest("Ops Team", null, Array.Empty<Guid>()));
        var second = await service.CreateAsync(
            actor,
            new CreateRoleRequest("Ops-Team", null, Array.Empty<Guid>()));

        Assert.Equal("ops_team", first.Code);
        Assert.Equal("ops_team_2", second.Code);
        Assert.Equal("platform", first.Scope);
        Assert.Equal("platform", second.Scope);
    }

    private sealed class FakeAuditService : IAuditService
    {
        public Task WriteAsync(
            string action,
            Actor? actor,
            Guid? targetId,
            string? targetType,
            string? detail,
            string? ipAddress = null,
            CancellationToken ct = default)
            => Task.CompletedTask;

        public Task<PagedResult<AuditLogDto>> ListAsync(
            int page,
            int pageSize,
            string? search,
            string? actorType,
            string? resourceType,
            CancellationToken ct = default)
            => Task.FromResult(new PagedResult<AuditLogDto>(page, pageSize, 0, 0, []));
    }

    private sealed class FakePermissionCache : IPermissionCache
    {
        public Task<IReadOnlySet<string>> GetUserPermissionsAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>());

        public void InvalidateUser(Guid userId) { }
        public void InvalidateAll() { }
    }
}
