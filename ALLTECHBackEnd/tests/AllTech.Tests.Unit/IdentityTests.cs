using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using AllTech.Identity.Implementation.Interfaces;
using AllTech.Identity.Implementation.Notifications.Interfaces;
using AllTech.Identity.Implementation.Services;
using AllTech.Identity.Infrastructure.DataContexts;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;
using AllTech.Shared.Options;

namespace AllTech.Tests.Unit;

public class PasswordHasherTests
{
    private readonly PasswordHasher _hasher = new();

    [Fact]
    public void HashThenVerify_ReturnsTrueForCorrectPassword()
    {
        var password = "Str0ng-Passw0rd!";
        var hash = _hasher.Hash(password);

        Assert.True(_hasher.Verify(password, hash));
    }

    [Fact]
    public void Verify_ReturnsFalseForWrongPassword()
    {
        var hash = _hasher.Hash("Str0ng-Passw0rd!");

        Assert.False(_hasher.Verify("wrong-password", hash));
    }

    [Fact]
    public void Hash_ProducesUniqueSalts()
    {
        var password = "Str0ng-Passw0rd!";

        Assert.NotEqual(_hasher.Hash(password), _hasher.Hash(password));
    }

    [Fact]
    public void Verify_HandlesMalformedHashGracefully()
    {
        Assert.False(_hasher.Verify("anything", "not-a-valid-hash"));
        Assert.False(_hasher.Verify("anything", "PBKDF2-SHA256$abc$!!!$###"));
        Assert.False(_hasher.Verify("anything", ""));
        Assert.False(_hasher.Verify("anything", null!));
    }
}

public class PasswordPolicyTests
{
    [Theory]
    [InlineData("Str0ng-Passw0rd!")]
    [InlineData("aB3#cdefghij")]
    public void EnsureValid_AcceptsStrongPasswords(string password)
    {
        PasswordPolicy.EnsureValid(password);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("onlylowercase")]
    [InlineData("NoSymbolsOrDigits123")]
    [InlineData("ALLUPPER-NODIGIT!")]
    [InlineData("NODigitsHere-Again!")]
    public void EnsureValid_RejectsWeakPasswords(string password)
    {
        Assert.Throws<DomainException>(() => PasswordPolicy.EnsureValid(password));
    }
}

public class ForgotPasswordAndResetPasswordTests
{
    private class FakeAuditService : IAuditService
    {
        public List<string> Actions { get; } = [];
        public Task WriteAsync(string action, Actor? actor, Guid? targetId, string? targetType, string? detail, string? ipAddress = null, CancellationToken ct = default)
        {
            Actions.Add(action);
            return Task.CompletedTask;
        }

        public Task<PagedResult<AuditLogDto>> ListAsync(int page, int pageSize, string? search, string? actorType, string? resourceType, CancellationToken ct = default)
            => Task.FromResult(new PagedResult<AuditLogDto>(1, 10, 0, 0, []));
    }

    private class FakeEmailSender : IEmailSender
    {
        public List<(string To, string Subject, string Body)> SentEmails { get; } = [];
        public Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default)
        {
            SentEmails.Add((to, subject, htmlBody));
            return Task.CompletedTask;
        }
    }

    private class FakeTokenService : ITokenService
    {
        public string CreateAccessToken(Actor actor, string fullName, string userType, IReadOnlyList<string> roles, IReadOnlyList<string> permissions,
            bool mfaAuthenticated = false, bool mfaSetupRequired = false)
            => "fake.jwt.token";
    }

    private class FakeLoginThrottleService : ILoginThrottleService
    {
        public void Check(string email, string? ipAddress) { }
        public void RecordFailure(string email, string? ipAddress) { }
        public void Reset(string email) { }
    }

    private static IdentityDbContext CreateInMemoryDbContext()
    {
        var options = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<AllTech.Identity.Infrastructure.DataContexts.IdentityDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        return new AllTech.Identity.Infrastructure.DataContexts.IdentityDbContext(options);
    }

    [Fact]
    public async Task ForgotPasswordAsync_RegisteredMerchant_GeneratesTokenAndSendsEmail()
    {
        using var db = CreateInMemoryDbContext();
        var hasher = new PasswordHasher();
        var emailSender = new FakeEmailSender();
        var audit = new FakeAuditService();
        var secOptions = new SecurityOptions
        {
            PublicBaseUrl = "http://localhost:7071",
            MerchantPublicBaseUrl = "http://localhost:7073",
            AllowedOrigins = ["http://localhost:7073"]
        };

        var user = new AllTech.Identity.Infrastructure.Models.User
        {
            Phone = "251911223344",
            Email = "merchant@alltech.et",
            FullName = "Abebe Bikila",
            Type = AllTech.Identity.Infrastructure.Enums.UserType.Merchant,
            Status = AllTech.Identity.Infrastructure.Enums.UserStatus.Active,
            PasswordHash = hasher.Hash("Str0ng-Passw0rd!")
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var authService = new AuthService(
            db,
            hasher,
            new FakeTokenService(),
            audit,
            new FakeLoginThrottleService(),
            emailSender,
            secOptions,
            TestMfa.For(db),
            new AllTech.Identity.Implementation.Options.MfaOptions());

        var request = new AllTech.Identity.Implementation.DTOs.ForgotPasswordRequest(
            Phone: "+251 911 22 33 44",
            RequiredType: "Merchant",
            ClientBaseUrl: "http://localhost:7073");

        await authService.ForgotPasswordAsync(request, "127.0.0.1");

        // Verify email sent
        Assert.Single(emailSender.SentEmails);
        var sent = emailSender.SentEmails[0];
        Assert.Equal("merchant@alltech.et", sent.To);
        Assert.Contains("Reset Your AllTech Password", sent.Subject);
        Assert.Contains("http://localhost:7073/auth/reset-password", sent.Body);
        Assert.Contains("251911223344", sent.Body);

        // Verify DB updated with reset token and expiration
        var updated = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(db.Users, u => u.Phone == "251911223344");
        Assert.NotNull(updated);
        Assert.NotNull(updated.PasswordResetTokenHash);
        Assert.NotNull(updated.PasswordResetExpiresAtUtc);
        Assert.True(updated.PasswordResetExpiresAtUtc > DateTime.UtcNow);
    }

    [Fact]
    public async Task ForgotPasswordAsync_UnknownPhone_DoesNotSendEmail()
    {
        using var db = CreateInMemoryDbContext();
        var hasher = new PasswordHasher();
        var emailSender = new FakeEmailSender();

        var authService = new AuthService(
            db,
            hasher,
            new FakeTokenService(),
            new FakeAuditService(),
            new FakeLoginThrottleService(),
            emailSender,
            new SecurityOptions(),
            TestMfa.For(db),
            new AllTech.Identity.Implementation.Options.MfaOptions());

        var request = new AllTech.Identity.Implementation.DTOs.ForgotPasswordRequest("+251 999 99 99 99");
        await authService.ForgotPasswordAsync(request, "127.0.0.1");

        Assert.Empty(emailSender.SentEmails);
    }

    [Fact]
    public async Task ForgotPasswordAsync_MismatchedType_DoesNotSendEmail()
    {
        using var db = CreateInMemoryDbContext();
        var hasher = new PasswordHasher();
        var emailSender = new FakeEmailSender();

        var staffUser = new AllTech.Identity.Infrastructure.Models.User
        {
            Phone = "251911000000",
            Email = "admin@alltech.et",
            FullName = "Admin User",
            Type = AllTech.Identity.Infrastructure.Enums.UserType.Staff,
            Status = AllTech.Identity.Infrastructure.Enums.UserStatus.Active,
            PasswordHash = hasher.Hash("Str0ng-Passw0rd!")
        };
        db.Users.Add(staffUser);
        await db.SaveChangesAsync();

        var authService = new AuthService(
            db,
            hasher,
            new FakeTokenService(),
            new FakeAuditService(),
            new FakeLoginThrottleService(),
            emailSender,
            new SecurityOptions(),
            TestMfa.For(db),
            new AllTech.Identity.Implementation.Options.MfaOptions());

        // Merchant portal requests reset for a staff user
        var request = new AllTech.Identity.Implementation.DTOs.ForgotPasswordRequest(
            Phone: "251911000000",
            RequiredType: "Merchant");

        await authService.ForgotPasswordAsync(request, "127.0.0.1");

        // Should NOT send email to staff user when merchant is requested
        Assert.Empty(emailSender.SentEmails);
    }

    [Fact]
    public async Task ResetPasswordAsync_ValidToken_SuccessfullyUpdatesPasswordAndClearsToken()
    {
        using var db = CreateInMemoryDbContext();
        var hasher = new PasswordHasher();
        var emailSender = new FakeEmailSender();
        var audit = new FakeAuditService();

        var rawToken = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        var tokenHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(rawToken)));

        var user = new AllTech.Identity.Infrastructure.Models.User
        {
            Phone = "251911223344",
            Email = "merchant@alltech.et",
            FullName = "Abebe Bikila",
            Type = AllTech.Identity.Infrastructure.Enums.UserType.Merchant,
            Status = AllTech.Identity.Infrastructure.Enums.UserStatus.Active,
            PasswordHash = hasher.Hash("Old-Passw0rd!"),
            PasswordResetTokenHash = tokenHash,
            PasswordResetExpiresAtUtc = DateTime.UtcNow.AddMinutes(30)
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var authService = new AuthService(
            db,
            hasher,
            new FakeTokenService(),
            audit,
            new FakeLoginThrottleService(),
            emailSender,
            new SecurityOptions(),
            TestMfa.For(db),
            new AllTech.Identity.Implementation.Options.MfaOptions());

        var newPassword = "BrandNew-StrongPassw0rd#2026";
        var request = new AllTech.Identity.Implementation.DTOs.PasswordResetRequest(
            Phone: "251911223344",
            Token: rawToken,
            NewPassword: newPassword);

        await authService.ResetPasswordAsync(request);

        var updated = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(db.Users, u => u.Phone == "251911223344");
        Assert.NotNull(updated);
        Assert.Null(updated.PasswordResetTokenHash);
        Assert.Null(updated.PasswordResetExpiresAtUtc);
        Assert.True(hasher.Verify(newPassword, updated.PasswordHash));
        Assert.False(hasher.Verify("Old-Passw0rd!", updated.PasswordHash));
    }

    [Fact]
    public async Task ResetPasswordAsync_ExpiredToken_ThrowsDomainException()
    {
        using var db = CreateInMemoryDbContext();
        var hasher = new PasswordHasher();

        var rawToken = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        var tokenHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(rawToken)));

        var user = new AllTech.Identity.Infrastructure.Models.User
        {
            Phone = "251911223344",
            Email = "merchant@alltech.et",
            FullName = "Abebe Bikila",
            Type = AllTech.Identity.Infrastructure.Enums.UserType.Merchant,
            Status = AllTech.Identity.Infrastructure.Enums.UserStatus.Active,
            PasswordHash = hasher.Hash("Old-Passw0rd!"),
            PasswordResetTokenHash = tokenHash,
            PasswordResetExpiresAtUtc = DateTime.UtcNow.AddMinutes(-10) // Expired!
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var authService = new AuthService(
            db,
            hasher,
            new FakeTokenService(),
            new FakeAuditService(),
            new FakeLoginThrottleService(),
            new FakeEmailSender(),
            new SecurityOptions(),
            TestMfa.For(db),
            new AllTech.Identity.Implementation.Options.MfaOptions());

        var request = new AllTech.Identity.Implementation.DTOs.PasswordResetRequest(
            Phone: "251911223344",
            Token: rawToken,
            NewPassword: "BrandNew-StrongPassw0rd#2026");

        var ex = await Assert.ThrowsAsync<DomainException>(() => authService.ResetPasswordAsync(request));
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("auth.reset_invalid", ex.Code);
    }
}

/// <summary>A real MFA service over the test database, for tests that build AuthService directly.</summary>
internal static class TestMfa
{
    public static AllTech.Identity.Implementation.Services.MfaService For(AllTech.Identity.Infrastructure.DataContexts.IdentityDbContext db) => new(
        db,
        new AllTech.Identity.Implementation.Services.PasswordHasher(),
        new AllTech.Identity.Implementation.Services.AuditService(db),
        new AllTech.Identity.Implementation.Services.MfaSecretProtector(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)),
        new AllTech.Identity.Implementation.Options.MfaOptions(),
        TimeProvider.System);
}
