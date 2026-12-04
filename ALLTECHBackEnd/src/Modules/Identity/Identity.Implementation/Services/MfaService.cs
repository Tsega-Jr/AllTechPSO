using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using AllTech.Identity.Implementation.DTOs;
using AllTech.Identity.Implementation.Interfaces;
using AllTech.Identity.Implementation.Options;
using AllTech.Identity.Infrastructure.DataContexts;
using AllTech.Identity.Infrastructure.Enums;
using AllTech.Identity.Infrastructure.Models;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;

namespace AllTech.Identity.Implementation.Services;

public interface IMfaService
{
    Task<MfaStatusDto> GetStatusAsync(Actor actor, CancellationToken ct = default);

    /// <summary>Issues a new authenticator secret, pending until confirmed with <see cref="EnableAsync"/>.</summary>
    Task<MfaSetupDto> BeginSetupAsync(Actor actor, CancellationToken ct = default);

    /// <summary>Confirms the pending secret with a code and returns single-use recovery codes (shown once).</summary>
    Task<MfaRecoveryCodesDto> EnableAsync(Actor actor, MfaCodeRequest request, CancellationToken ct = default);

    Task DisableAsync(Actor actor, MfaDisableRequest request, CancellationToken ct = default);

    Task<MfaRecoveryCodesDto> RegenerateRecoveryCodesAsync(Actor actor, MfaCodeRequest request, CancellationToken ct = default);

    /// <summary>True when policy requires this user to enrol before using guarded endpoints.</summary>
    bool IsSetupRequired(User user);

    /// <summary>
    /// Checks an authenticator code (or, when allowed, a recovery code) and records its use on the
    /// tracked user: the TOTP step for replay protection, or removal of the spent recovery code.
    /// </summary>
    bool TryConsumeCode(User user, string code, bool allowRecoveryCode, out bool usedRecoveryCode);
}

public class MfaService(
    IdentityDbContext db,
    IPasswordHasher passwordHasher,
    IAuditService audit,
    MfaSecretProtector protector,
    MfaOptions options,
    TimeProvider time) : IMfaService
{
    private const int RecoveryCodeCount = 10;

    public async Task<MfaStatusDto> GetStatusAsync(Actor actor, CancellationToken ct = default)
    {
        var user = await LoadAsync(actor, tracked: false, ct);
        return new MfaStatusDto(user.MfaEnabled, user.MfaEnabledAtUtc, RecoveryHashes(user).Count, IsPolicyRequired(user));
    }

    public async Task<MfaSetupDto> BeginSetupAsync(Actor actor, CancellationToken ct = default)
    {
        var user = await LoadAsync(actor, tracked: true, ct);
        if (user.MfaEnabled)
        {
            throw new DomainException(409, "mfa.already_enabled", "Two-factor authentication is already on. Turn it off first to move to a new device.");
        }

        var secret = Totp.GenerateSecret();
        user.MfaPendingSecretProtected = protector.Protect(secret);
        user.UpdatedAtUtc = Now();
        await db.SaveChangesAsync(ct);

        var key = Base32.Encode(secret);
        var grouped = string.Join(' ', Enumerable.Range(0, (key.Length + 3) / 4).Select(i => key.Substring(i * 4, Math.Min(4, key.Length - i * 4))));
        return new MfaSetupDto(grouped, Totp.OtpAuthUri(options.Issuer, user.Phone, secret));
    }

    public async Task<MfaRecoveryCodesDto> EnableAsync(Actor actor, MfaCodeRequest request, CancellationToken ct = default)
    {
        var user = await LoadAsync(actor, tracked: true, ct);
        if (user.MfaEnabled)
        {
            throw new DomainException(409, "mfa.already_enabled", "Two-factor authentication is already on.");
        }
        if (user.MfaPendingSecretProtected is null)
        {
            throw new DomainException(409, "mfa.setup_not_started", "Start the setup again to get a new key.");
        }

        var secret = protector.Unprotect(user.MfaPendingSecretProtected);
        if (!Totp.Verify(secret, Normalize(request.Code), Now(), null, out var step))
        {
            await audit.WriteAsync("auth.mfa_enable_failed", actor, user.Id, nameof(User), "MFA setup code rejected.", ct: ct);
            throw InvalidCode();
        }

        user.MfaSecretProtected = user.MfaPendingSecretProtected;
        user.MfaPendingSecretProtected = null;
        user.MfaEnabled = true;
        user.MfaEnabledAtUtc = Now();
        user.MfaLastUsedStep = step;
        var codes = IssueRecoveryCodes(user);
        user.UpdatedAtUtc = Now();
        await db.SaveChangesAsync(ct);

        await audit.WriteAsync("auth.mfa_enabled", actor, user.Id, nameof(User), "Two-factor authentication turned on.", ct: ct);
        return new MfaRecoveryCodesDto(codes);
    }

    public async Task DisableAsync(Actor actor, MfaDisableRequest request, CancellationToken ct = default)
    {
        var user = await LoadAsync(actor, tracked: true, ct);
        if (!user.MfaEnabled)
        {
            throw new DomainException(409, "mfa.not_enabled", "Two-factor authentication is not on.");
        }
        if (IsPolicyRequired(user))
        {
            throw new DomainException(409, "mfa.required", "Two-factor authentication is required for staff accounts and cannot be turned off.");
        }

        if (!passwordHasher.Verify(request.Password ?? string.Empty, user.PasswordHash) ||
            !TryConsumeCode(user, request.Code, allowRecoveryCode: true, out _))
        {
            await db.SaveChangesAsync(ct); // keep any consumed state consistent
            await audit.WriteAsync("auth.mfa_disable_failed", actor, user.Id, nameof(User), "MFA disable rejected: wrong password or code.", ct: ct);
            throw new DomainException(400, "mfa.verification_failed", "The password or code is incorrect.");
        }

        Clear(user);
        user.UpdatedAtUtc = Now();
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("auth.mfa_disabled", actor, user.Id, nameof(User), "Two-factor authentication turned off by the user.", ct: ct);
    }

    public async Task<MfaRecoveryCodesDto> RegenerateRecoveryCodesAsync(Actor actor, MfaCodeRequest request, CancellationToken ct = default)
    {
        var user = await LoadAsync(actor, tracked: true, ct);
        if (!user.MfaEnabled)
        {
            throw new DomainException(409, "mfa.not_enabled", "Two-factor authentication is not on.");
        }

        // Only a fresh authenticator code: a recovery code must not mint new recovery codes.
        if (!TryConsumeCode(user, request.Code, allowRecoveryCode: false, out _))
        {
            throw InvalidCode();
        }

        var codes = IssueRecoveryCodes(user);
        user.UpdatedAtUtc = Now();
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("auth.mfa_recovery_regenerated", actor, user.Id, nameof(User), "Recovery codes regenerated.", ct: ct);
        return new MfaRecoveryCodesDto(codes);
    }

    public bool IsSetupRequired(User user) => IsPolicyRequired(user) && !user.MfaEnabled;

    public bool TryConsumeCode(User user, string code, bool allowRecoveryCode, out bool usedRecoveryCode)
    {
        usedRecoveryCode = false;
        if (!user.MfaEnabled || user.MfaSecretProtected is null)
        {
            return false;
        }

        var normalized = Normalize(code);
        if (normalized.Length == Totp.Digits && normalized.All(char.IsAsciiDigit))
        {
            var secret = protector.Unprotect(user.MfaSecretProtected);
            if (!Totp.Verify(secret, normalized, Now(), user.MfaLastUsedStep, out var step))
            {
                return false;
            }
            user.MfaLastUsedStep = step;
            return true;
        }

        if (!allowRecoveryCode)
        {
            return false;
        }

        var hash = HashRecoveryCode(normalized);
        var hashes = RecoveryHashes(user);
        var match = hashes.FirstOrDefault(h => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(h), Encoding.ASCII.GetBytes(hash)));
        if (match is null)
        {
            return false;
        }

        hashes.Remove(match);
        user.MfaRecoveryCodeHashes = string.Join(';', hashes);
        usedRecoveryCode = true;
        return true;
    }

    /// <summary>Removes every MFA artefact (used by disable and by an administrator reset).</summary>
    public static void Clear(User user)
    {
        user.MfaEnabled = false;
        user.MfaEnabledAtUtc = null;
        user.MfaSecretProtected = null;
        user.MfaPendingSecretProtected = null;
        user.MfaLastUsedStep = null;
        user.MfaRecoveryCodeHashes = null;
        user.MfaChallengeHash = null;
        user.MfaChallengeExpiresAtUtc = null;
        user.MfaChallengeFailures = 0;
    }

    private bool IsPolicyRequired(User user) => options.RequiredForStaff && user.Type == UserType.Staff;

    private List<string> IssueRecoveryCodes(User user)
    {
        var codes = new List<string>(RecoveryCodeCount);
        var hashes = new List<string>(RecoveryCodeCount);
        for (var i = 0; i < RecoveryCodeCount; i++)
        {
            // 10 base32 characters = 50 bits of entropy, shown as xxxxx-xxxxx.
            var raw = Base32.Encode(RandomNumberGenerator.GetBytes(7))[..10].ToLowerInvariant();
            codes.Add($"{raw[..5]}-{raw[5..]}");
            hashes.Add(HashRecoveryCode(raw));
        }
        user.MfaRecoveryCodeHashes = string.Join(';', hashes);
        return codes;
    }

    private static List<string> RecoveryHashes(User user)
        => string.IsNullOrEmpty(user.MfaRecoveryCodeHashes)
            ? []
            : user.MfaRecoveryCodeHashes.Split(';', StringSplitOptions.RemoveEmptyEntries).ToList();

    /// <summary>Recovery codes are high-entropy random values, so a plain SHA-256 is enough.</summary>
    private static string HashRecoveryCode(string normalized)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));

    private static string Normalize(string? code)
        => new((code ?? string.Empty).Where(char.IsAsciiLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private async Task<User> LoadAsync(Actor actor, bool tracked, CancellationToken ct)
    {
        var query = tracked ? db.Users : db.Users.AsNoTracking();
        return await query.FirstOrDefaultAsync(u => u.Id == actor.UserId, ct)
            ?? throw new DomainException(401, "auth.user_missing", "The account for this session no longer exists.");
    }

    private DateTime Now() => time.GetUtcNow().UtcDateTime;

    private static DomainException InvalidCode() => new(400, "mfa.invalid_code", "That code is not valid. Check your authenticator app and try again.");
}
