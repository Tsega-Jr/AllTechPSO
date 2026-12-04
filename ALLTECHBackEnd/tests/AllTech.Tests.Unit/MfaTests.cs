using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using AllTech.Identity.Implementation.DTOs;
using AllTech.Identity.Implementation.Interfaces;
using AllTech.Identity.Implementation.Notifications.Interfaces;
using AllTech.Identity.Implementation.Options;
using AllTech.Identity.Implementation.Services;
using AllTech.Identity.Infrastructure.DataContexts;
using AllTech.Identity.Infrastructure.Enums;
using AllTech.Identity.Infrastructure.Models;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;
using AllTech.Shared.Options;

namespace AllTech.Tests.Unit;

public class TotpTests
{
    private static readonly byte[] RfcSecret = Encoding.ASCII.GetBytes("12345678901234567890");

    [Theory]
    // RFC 6238 Appendix B (SHA-1); the 6-digit code is the last six digits of the 8-digit value.
    [InlineData(59L, "94287082")]
    [InlineData(1111111109L, "07081804")]
    [InlineData(1234567890L, "89005924")]
    [InlineData(2000000000L, "69279037")]
    public void MatchesRfc6238Vectors(long unixSeconds, string expected)
    {
        var step = unixSeconds / Totp.PeriodSeconds;
        Assert.Equal(expected, Totp.Compute(RfcSecret, step, 8));
        Assert.Equal(expected[2..], Totp.Compute(RfcSecret, step));
    }

    [Fact]
    public void AcceptsOneStepOfClockDriftButNotTwo()
    {
        var now = new DateTime(2026, 11, 11, 12, 0, 0, DateTimeKind.Utc);
        var step = Totp.StepAt(now);

        Assert.True(Totp.Verify(RfcSecret, Totp.Compute(RfcSecret, step - 1), now, null, out _));
        Assert.True(Totp.Verify(RfcSecret, Totp.Compute(RfcSecret, step + 1), now, null, out _));
        Assert.False(Totp.Verify(RfcSecret, Totp.Compute(RfcSecret, step - 2), now, null, out _));
    }

    [Fact]
    public void RejectsReplayOfAnAlreadyUsedStep()
    {
        var now = new DateTime(2026, 11, 11, 12, 0, 0, DateTimeKind.Utc);
        var code = Totp.Compute(RfcSecret, Totp.StepAt(now));

        Assert.True(Totp.Verify(RfcSecret, code, now, null, out var used));
        Assert.False(Totp.Verify(RfcSecret, code, now, used, out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12a456")]
    public void RejectsMalformedCodes(string code)
        => Assert.False(Totp.Verify(RfcSecret, code, DateTime.UtcNow, null, out _));

    [Fact]
    public void Base32MatchesRfc4648AndRoundTrips()
    {
        Assert.Equal("MZXW6YTBOI", Base32.Encode(Encoding.ASCII.GetBytes("foobar")));
        var secret = Totp.GenerateSecret();
        Assert.Equal(secret, Base32.Decode(Base32.Encode(secret)));
        Assert.Equal(secret, Base32.Decode(Base32.Encode(secret).ToLowerInvariant()));
    }

    [Fact]
    public void OtpAuthUriCarriesIssuerAccountAndSecret()
    {
        var uri = Totp.OtpAuthUri("AllTech", "251911000001", RfcSecret);
        Assert.StartsWith("otpauth://totp/AllTech:251911000001?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&issuer=AllTech", uri);
    }
}

public class MfaSecretProtectorTests
{
    private static readonly byte[] Key = RandomNumberGenerator.GetBytes(32);

    [Fact]
    public void RoundTripsAndDoesNotStoreThePlainSecret()
    {
        var protector = new MfaSecretProtector(Key);
        var secret = Totp.GenerateSecret();

        var stored = protector.Protect(secret);

        Assert.StartsWith("v1:", stored);
        Assert.DoesNotContain(Base32.Encode(secret), stored);
        Assert.Equal(secret, protector.Unprotect(stored));
    }

    [Fact]
    public void TamperedOrForeignCiphertextIsRejected()
    {
        var stored = new MfaSecretProtector(Key).Protect(Totp.GenerateSecret());
        var bytes = Convert.FromBase64String(stored[3..]);
        bytes[15] ^= 0xFF;

        Assert.ThrowsAny<CryptographicException>(() => new MfaSecretProtector(Key).Unprotect("v1:" + Convert.ToBase64String(bytes)));
        Assert.ThrowsAny<CryptographicException>(() => new MfaSecretProtector(RandomNumberGenerator.GetBytes(32)).Unprotect(stored));
    }
}

/// <summary>In-memory Identity database plus the real auth/MFA services.</summary>
public sealed class MfaTestHost
{
    public const string Password = "Str0ng-Passw0rd!";
    public FakeTimeProvider Time { get; } = new(DateTimeOffset.UtcNow);
    public MfaOptions Options { get; } = new();
    public SecurityOptions Security { get; } = new();
    public MfaSecretProtector Protector { get; } = new(RandomNumberGenerator.GetBytes(32));
    private readonly string _dbName = Guid.NewGuid().ToString();
    private readonly LoginThrottleService _throttle;

    public MfaTestHost() => _throttle = new LoginThrottleService(Security);

    public IdentityDbContext NewDb() => new(new DbContextOptionsBuilder<IdentityDbContext>().UseInMemoryDatabase(_dbName).Options);

    public MfaService Mfa(IdentityDbContext db) => new(db, new PasswordHasher(), new AuditService(db), Protector, Options, Time);

    public AuthService Auth(IdentityDbContext db) => new(
        db, new PasswordHasher(), new FakeTokens(), new AuditService(db), _throttle, new NoEmail(), Security, Mfa(db), Options);

    public async Task<User> CreateUserAsync(UserType type = UserType.Staff, string phone = "251911000001")
    {
        var db = NewDb();
        var user = new User
        {
            Phone = phone,
            FullName = "Test Staff",
            Type = type,
            Status = UserStatus.Active,
            PasswordHash = new PasswordHasher().Hash(Password)
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    /// <summary>Runs setup + enable and returns the raw secret and recovery codes.</summary>
    public async Task<(byte[] Secret, IReadOnlyList<string> RecoveryCodes)> EnrolAsync(User user)
    {
        var actor = new Actor(user.Id, string.Empty);
        var setup = await Mfa(NewDb()).BeginSetupAsync(actor);
        var secret = Base32.Decode(setup.SecretKey);
        var codes = await Mfa(NewDb()).EnableAsync(actor, new MfaCodeRequest(CurrentCode(secret)));
        // The enable code's step is now used; move on so the next code is fresh.
        Time.Advance(TimeSpan.FromSeconds(Totp.PeriodSeconds));
        return (secret, codes.RecoveryCodes);
    }

    public string CurrentCode(byte[] secret) => Totp.Compute(secret, Totp.StepAt(Time.GetUtcNow().UtcDateTime));

    public sealed class FakeTokens : ITokenService
    {
        public string CreateAccessToken(Actor actor, string fullName, string userType, IReadOnlyList<string> roles,
            IReadOnlyList<string> permissions, bool mfaAuthenticated = false, bool mfaSetupRequired = false)
            => $"token|{actor.UserId}|mfa={mfaAuthenticated}|setup={mfaSetupRequired}";
    }

    private sealed class NoEmail : IEmailSender
    {
        public Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default) => Task.CompletedTask;
    }
}

public class MfaServiceTests
{
    private readonly MfaTestHost _host = new();

    [Fact]
    public async Task EnrolmentStoresOnlyEncryptedSecretAndHashedRecoveryCodes()
    {
        var user = await _host.CreateUserAsync();
        var (secret, codes) = await _host.EnrolAsync(user);

        Assert.Equal(10, codes.Count);
        Assert.All(codes, c => Assert.Matches("^[a-z2-7]{5}-[a-z2-7]{5}$", c));

        var stored = await _host.NewDb().Users.SingleAsync(u => u.Id == user.Id);
        Assert.True(stored.MfaEnabled);
        Assert.Null(stored.MfaPendingSecretProtected);
        Assert.DoesNotContain(Base32.Encode(secret), stored.MfaSecretProtected);
        Assert.DoesNotContain(codes[0].Replace("-", ""), stored.MfaRecoveryCodeHashes);

        var status = await _host.Mfa(_host.NewDb()).GetStatusAsync(new Actor(user.Id, ""));
        Assert.True(status.Enabled);
        Assert.Equal(10, status.RecoveryCodesRemaining);
    }

    [Fact]
    public async Task EnableRejectsAWrongCode()
    {
        var user = await _host.CreateUserAsync();
        var actor = new Actor(user.Id, "");
        await _host.Mfa(_host.NewDb()).BeginSetupAsync(actor);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            _host.Mfa(_host.NewDb()).EnableAsync(actor, new MfaCodeRequest("000000")));

        Assert.Equal("mfa.invalid_code", ex.Code);
        Assert.False((await _host.NewDb().Users.SingleAsync(u => u.Id == user.Id)).MfaEnabled);
    }

    [Fact]
    public async Task RecoveryCodeWorksOnlyOnce()
    {
        var user = await _host.CreateUserAsync();
        var (_, codes) = await _host.EnrolAsync(user);

        var db = _host.NewDb();
        var tracked = await db.Users.SingleAsync(u => u.Id == user.Id);
        var mfa = _host.Mfa(db);

        Assert.True(mfa.TryConsumeCode(tracked, codes[3].ToUpperInvariant(), allowRecoveryCode: true, out var used));
        Assert.True(used);
        Assert.False(mfa.TryConsumeCode(tracked, codes[3], allowRecoveryCode: true, out _));
        Assert.False(mfa.TryConsumeCode(tracked, codes[4], allowRecoveryCode: false, out _));
    }

    [Fact]
    public async Task DisableNeedsPasswordAndCode()
    {
        var user = await _host.CreateUserAsync();
        var (secret, _) = await _host.EnrolAsync(user);
        var actor = new Actor(user.Id, "");

        var wrong = await Assert.ThrowsAsync<DomainException>(() =>
            _host.Mfa(_host.NewDb()).DisableAsync(actor, new MfaDisableRequest("wrong-password", _host.CurrentCode(secret))));
        Assert.Equal("mfa.verification_failed", wrong.Code);

        await _host.Mfa(_host.NewDb()).DisableAsync(actor, new MfaDisableRequest(MfaTestHost.Password, _host.CurrentCode(secret)));
        var stored = await _host.NewDb().Users.SingleAsync(u => u.Id == user.Id);
        Assert.False(stored.MfaEnabled);
        Assert.Null(stored.MfaSecretProtected);
        Assert.Null(stored.MfaRecoveryCodeHashes);
    }

    [Fact]
    public async Task StaffCannotDisableWhenPolicyRequiresIt()
    {
        _host.Options.RequiredForStaff = true;
        var user = await _host.CreateUserAsync();
        var (secret, _) = await _host.EnrolAsync(user);

        var ex = await Assert.ThrowsAsync<DomainException>(() => _host.Mfa(_host.NewDb())
            .DisableAsync(new Actor(user.Id, ""), new MfaDisableRequest(MfaTestHost.Password, _host.CurrentCode(secret))));

        Assert.Equal("mfa.required", ex.Code);
    }
}

public class MfaLoginTests
{
    private readonly MfaTestHost _host = new();

    [Fact]
    public async Task AccountWithoutMfaLogsInDirectly()
    {
        var user = await _host.CreateUserAsync();

        var result = await _host.Auth(_host.NewDb()).LoginAsync(new LoginRequest("+251911000001", MfaTestHost.Password), "10.0.0.1");

        Assert.Null(result.Mfa);
        Assert.Equal($"token|{user.Id}|mfa=False|setup=False", result.Session!.AccessToken);
    }

    [Fact]
    public async Task AccountWithMfaGetsAChallengeThenASessionForTheRightCode()
    {
        var user = await _host.CreateUserAsync();
        var (secret, _) = await _host.EnrolAsync(user);

        var login = await _host.Auth(_host.NewDb()).LoginAsync(new LoginRequest("0911000001", MfaTestHost.Password), "10.0.0.1");

        Assert.Null(login.Session);
        Assert.NotNull(login.Mfa);

        var session = await _host.Auth(_host.NewDb()).VerifyMfaAsync(
            new MfaVerifyRequest(login.Mfa!.MfaToken, _host.CurrentCode(secret)), "10.0.0.1");

        Assert.Equal($"token|{user.Id}|mfa=True|setup=False", session.AccessToken);

        // The challenge is single-use.
        var reuse = await Assert.ThrowsAsync<DomainException>(() => _host.Auth(_host.NewDb())
            .VerifyMfaAsync(new MfaVerifyRequest(login.Mfa.MfaToken, _host.CurrentCode(secret)), "10.0.0.1"));
        Assert.Equal("auth.mfa_challenge_invalid", reuse.Code);
    }

    [Fact]
    public async Task RecoveryCodeCompletesLogin()
    {
        var user = await _host.CreateUserAsync();
        var (_, codes) = await _host.EnrolAsync(user);
        var login = await _host.Auth(_host.NewDb()).LoginAsync(new LoginRequest("0911000001", MfaTestHost.Password), null);

        var session = await _host.Auth(_host.NewDb()).VerifyMfaAsync(new MfaVerifyRequest(login.Mfa!.MfaToken, codes[0]), null);

        Assert.Contains("mfa=True", session.AccessToken);
    }

    [Fact]
    public async Task WrongCodesEndTheChallengeAndLockTheAccount()
    {
        var user = await _host.CreateUserAsync();
        await _host.EnrolAsync(user);
        var login = await _host.Auth(_host.NewDb()).LoginAsync(new LoginRequest("0911000001", MfaTestHost.Password), null);

        DomainException? last = null;
        for (var i = 0; i < 5; i++)
        {
            last = await Assert.ThrowsAsync<DomainException>(() =>
                _host.Auth(_host.NewDb()).VerifyMfaAsync(new MfaVerifyRequest(login.Mfa!.MfaToken, "000000"), null));
        }

        Assert.Equal("auth.mfa_challenge_invalid", last!.Code);
        var stored = await _host.NewDb().Users.SingleAsync(u => u.Id == user.Id);
        Assert.Null(stored.MfaChallengeHash);
        Assert.NotNull(stored.LockedUntilUtc);
    }

    [Fact]
    public async Task ExpiredChallengeIsRejected()
    {
        var user = await _host.CreateUserAsync();
        var (secret, _) = await _host.EnrolAsync(user);
        var login = await _host.Auth(_host.NewDb()).LoginAsync(new LoginRequest("0911000001", MfaTestHost.Password), null);

        var db = _host.NewDb();
        var stored = await db.Users.SingleAsync(u => u.Id == user.Id);
        stored.MfaChallengeExpiresAtUtc = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<DomainException>(() => _host.Auth(_host.NewDb())
            .VerifyMfaAsync(new MfaVerifyRequest(login.Mfa!.MfaToken, _host.CurrentCode(secret)), null));
        Assert.Equal("auth.mfa_challenge_invalid", ex.Code);
    }

    [Fact]
    public async Task PolicyMarksUnenrolledStaffButNotMerchants()
    {
        _host.Options.RequiredForStaff = true;
        await _host.CreateUserAsync(UserType.Staff, "251911000001");
        await _host.CreateUserAsync(UserType.Merchant, "251911000002");

        var staff = await _host.Auth(_host.NewDb()).LoginAsync(new LoginRequest("0911000001", MfaTestHost.Password), null);
        var merchant = await _host.Auth(_host.NewDb()).LoginAsync(new LoginRequest("0911000002", MfaTestHost.Password), null);

        Assert.True(staff.Session!.MfaSetupRequired);
        Assert.Contains("setup=True", staff.Session.AccessToken);
        Assert.False(merchant.Session!.MfaSetupRequired);
    }
}

public class MfaEnforcementFilterTests
{
    private static async Task<IActionResult?> RunFilter(params Claim[] claims)
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")),
            RequestServices = new ServiceCollection().BuildServiceProvider()
        };
        var context = new AuthorizationFilterContext(
            new ActionContext(http, new RouteData(), new ActionDescriptor()), []);
        await new RequiresPermissionAttribute("payments.view").OnAuthorizationAsync(context);
        return context.Result;
    }

    [Fact]
    public async Task TokenAwaitingEnrolmentIsRefusedEvenWithThePermission()
    {
        var result = await RunFilter(
            new Claim("permission", "payments.view"),
            new Claim(PermissionClaimHelper.MfaSetupRequiredClaim, "true"));

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(403, objectResult.StatusCode);
        Assert.Equal("auth.mfa_enrollment_required", Assert.IsType<ApiResponse<object>>(objectResult.Value).Error!.Code);
    }

    [Fact]
    public async Task NormalTokenWithThePermissionPasses()
        => Assert.Null(await RunFilter(new Claim("permission", "payments.view")));
}
