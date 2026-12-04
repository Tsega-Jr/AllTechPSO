using AllTech.Shared.Http;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using AllTech.Identity.Infrastructure.Models;
using AllTech.Identity.Infrastructure.DataContexts;
using AllTech.Identity.Infrastructure.Enums;
using AllTech.Identity.Implementation.DTOs;
using AllTech.Shared.Exceptions;
using AllTech.Identity.Implementation.Interfaces;
using AllTech.Identity.Implementation.Notifications.Interfaces;
using AllTech.Shared.Options;
using AllTech.Identity.Implementation.Options;

namespace AllTech.Identity.Implementation.Services;

public class AuthService(
    IdentityDbContext db,
    IPasswordHasher passwordHasher,
    ITokenService tokenService,
    IAuditService audit,
    ILoginThrottleService throttle,
    IEmailSender emailSender,
    SecurityOptions securityOptions,
    IMfaService mfa,
    MfaOptions mfaOptions) : IAuthService
{
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);

    // Holds the same PBKDF2 cost as real logins so unknown emails take identical time.
    private static readonly string TimingHash = new PasswordHasher().Hash("jam-timing-fallback#$24");

public async Task<LoginResult> LoginAsync(LoginRequest request, string? ipAddress, CancellationToken ct = default)
    {
        var phone = PhoneRules.Normalize(request.Username);
        if (string.IsNullOrEmpty(phone))
        {
            throw InvalidCredentials();
        }

        throttle.Check(phone, ipAddress);

        var user = await db.Users.AsNoTracking()
            .Include(u => u.UserRoles)
            .FirstOrDefaultAsync(u => u.Phone == phone, ct);

        if (user is null)
        {
            passwordHasher.Verify(request.Password ?? string.Empty, TimingHash);
            throttle.RecordFailure(phone, ipAddress);
            await audit.WriteAsync(
                "auth.login_failed",
                null,
                null,
                nameof(User),
                $"Login attempt for unknown phone '{phone}'.",
                ipAddress,
                ct);
            throw InvalidCredentials();
        }

        if (user.LockedUntilUtc.HasValue && user.LockedUntilUtc > DateTime.UtcNow)
        {
            throttle.RecordFailure(phone, ipAddress);
            await audit.WriteAsync(
                "auth.login_blocked",
                null,
                user.Id,
                nameof(User),
                $"Login attempt for locked user '{phone}'.",
                ipAddress,
                ct);
            throw new DomainException(403, "auth.account_locked", "This account is temporarily locked due to multiple failed login attempts. Please try again later.");
        }

        if (user.Status == UserStatus.Suspended)
        {
            throttle.RecordFailure(phone, ipAddress);
            await audit.WriteAsync(
                "auth.login_blocked",
                null,
                user.Id,
                nameof(User),
                $"Login attempt for suspended user '{phone}'.",
                ipAddress,
                ct);
            throw new DomainException(403, "auth.account_suspended", "Your account has been suspended. Please contact an administrator.");
        }

        if (user.Status == UserStatus.Deactivated)
        {
            throttle.RecordFailure(phone, ipAddress);
            await audit.WriteAsync(
                "auth.login_blocked",
                null,
                user.Id,
                nameof(User),
                $"Login attempt for deactivated user '{phone}'.",
                ipAddress,
                ct);
            throw new DomainException(403, "auth.account_deactivated", "Your account has been deactivated. Please contact an administrator.");
        }

        if (user.Status == UserStatus.Pending)
        {
            throttle.RecordFailure(phone, ipAddress);
            await audit.WriteAsync(
                "auth.login_blocked",
                null,
                user.Id,
                nameof(User),
                $"Login attempt for pending user '{phone}'.",
                ipAddress,
                ct);
            throw new DomainException(403, "auth.account_pending", "Your account is pending activation. Please contact an administrator.");
        }

        if (user.Status != UserStatus.Active)
        {
            throttle.RecordFailure(phone, ipAddress);
            await audit.WriteAsync(
                "auth.login_blocked",
                null,
                user.Id,
                nameof(User),
                $"Login attempt for non-active user '{phone}' (status {user.Status}).",
                ipAddress,
                ct);
            throw new DomainException(403, "auth.account_inactive", $"Your account is {user.Status.ToString().ToLowerInvariant()}. Please contact an administrator.");
        }

        if (!passwordHasher.Verify(request.Password ?? string.Empty, user.PasswordHash))
        {
            var tracked = await db.Users.FirstAsync(u => u.Id == user.Id, ct);
            tracked.FailedLoginAttempts += 1;

            if (tracked.FailedLoginAttempts >= Math.Max(MaxFailedAttempts, securityOptions.MaxLoginAttempts))
            {
                tracked.LockedUntilUtc = DateTime.UtcNow.Add(LockDuration);
                tracked.FailedLoginAttempts = 0;
            }

            await db.SaveChangesAsync(ct);

            throttle.RecordFailure(phone, ipAddress);
            await audit.WriteAsync(
                "auth.login_failed",
                null,
                user.Id,
                nameof(User),
                $"Failed login for '{phone}' (attempt {tracked.FailedLoginAttempts}).",
                ipAddress,
                ct);

            throw InvalidCredentials();
        }

        if (!string.IsNullOrWhiteSpace(request.RequiredType))
        {
            if (!string.Equals(user.Type.ToString(), request.RequiredType.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                throttle.RecordFailure(phone, ipAddress);
                await audit.WriteAsync(
                    "auth.login_type_mismatch",
                    null,
                    user.Id,
                    nameof(User),
                    $"Login rejected for user '{phone}' of type '{user.Type}'. Expected type: '{request.RequiredType}'.",
                    ipAddress,
                    ct);
                throw new DomainException(403, "auth.invalid_user_type", "Access denied. Only merchant accounts are permitted to log in.");
            }
        }

        if (user.MfaEnabled)
        {
            // Password is right; the session is only issued after the second factor. The failed-attempt
            // counter is deliberately NOT reset here, so wrong codes keep counting toward the lockout.
            var challenged = await db.Users.FirstAsync(u => u.Id == user.Id, ct);
            var challengeToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            challenged.MfaChallengeHash = HashToken(challengeToken);
            challenged.MfaChallengeExpiresAtUtc = DateTime.UtcNow.AddMinutes(Math.Max(1, mfaOptions.ChallengeMinutes));
            challenged.MfaChallengeFailures = 0;
            await db.SaveChangesAsync(ct);

            await audit.WriteAsync("auth.mfa_challenge_issued", null, user.Id, nameof(User),
                $"Password accepted for '{phone}'; waiting for the second factor.", ipAddress, ct);

            return new LoginResult(null, new MfaChallengeDto(challengeToken, Math.Max(1, mfaOptions.ChallengeMinutes) * 60));
        }

        return new LoginResult(await CompleteLoginAsync(user.Id, phone, ipAddress, mfaAuthenticated: false, "Successful login", ct), null);
    }

    public async Task<AuthResponse> VerifyMfaAsync(MfaVerifyRequest request, string? ipAddress, CancellationToken ct = default)
    {
        var tokenHash = HashToken(request.MfaToken ?? string.Empty);
        var user = await db.Users.FirstOrDefaultAsync(u => u.MfaChallengeHash == tokenHash, ct);

        if (user is null ||
            user.MfaChallengeExpiresAtUtc is null || user.MfaChallengeExpiresAtUtc <= DateTime.UtcNow ||
            user.Status != UserStatus.Active ||
            (user.LockedUntilUtc.HasValue && user.LockedUntilUtc > DateTime.UtcNow))
        {
            throw new DomainException(401, "auth.mfa_challenge_invalid", "This sign-in has expired. Please log in again.");
        }

        if (!mfa.TryConsumeCode(user, request.Code, allowRecoveryCode: true, out var usedRecoveryCode))
        {
            user.MfaChallengeFailures += 1;
            user.FailedLoginAttempts += 1;
            var locked = user.FailedLoginAttempts >= Math.Max(MaxFailedAttempts, securityOptions.MaxLoginAttempts);
            if (locked)
            {
                user.LockedUntilUtc = DateTime.UtcNow.Add(LockDuration);
                user.FailedLoginAttempts = 0;
            }
            if (locked || user.MfaChallengeFailures >= Math.Max(1, mfaOptions.MaxChallengeFailures))
            {
                user.MfaChallengeHash = null;
                user.MfaChallengeExpiresAtUtc = null;
            }
            await db.SaveChangesAsync(ct);

            throttle.RecordFailure(user.Phone, ipAddress);
            await audit.WriteAsync("auth.mfa_failed", null, user.Id, nameof(User),
                $"Wrong second-factor code for '{user.Phone}' (challenge failure {user.MfaChallengeFailures}).", ipAddress, ct);

            throw user.MfaChallengeHash is null
                ? new DomainException(401, "auth.mfa_challenge_invalid", "Too many wrong codes. Please log in again.")
                : new DomainException(401, "auth.mfa_invalid_code", "That code is not valid. Check your authenticator app and try again.");
        }

        user.MfaChallengeHash = null;
        user.MfaChallengeExpiresAtUtc = null;
        user.MfaChallengeFailures = 0;
        await db.SaveChangesAsync(ct);

        var how = usedRecoveryCode ? "Successful login with a recovery code" : "Successful login with an authenticator code";
        return await CompleteLoginAsync(user.Id, user.Phone, ipAddress, mfaAuthenticated: true, how, ct);
    }

    private async Task<AuthResponse> CompleteLoginAsync(
        Guid userId, string phone, string? ipAddress, bool mfaAuthenticated, string auditText, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var trackedUser = await db.Users.Include(u => u.UserRoles).FirstAsync(u => u.Id == userId, ct);
        var user = trackedUser;
        var actor = new Actor(user.Id, user.Email ?? string.Empty);

        trackedUser.FailedLoginAttempts = 0;
        trackedUser.LockedUntilUtc = null;
        trackedUser.LastLoginAtUtc = now;
        trackedUser.LastLoginIp = ipAddress;
        await db.SaveChangesAsync(ct);

throttle.Reset(phone);

        var (roles, permissions) = await UserAccessResolver.ResolveAsync(db, user.Id, ct);

        await audit.WriteAsync(
            "auth.login_success",
            actor,
            user.Id,
            nameof(User),
            $"{auditText} for '{phone}'.",
            ipAddress,
            ct);

        var setupRequired = mfa.IsSetupRequired(trackedUser);
        var token = tokenService.CreateAccessToken(
            actor,
            trackedUser.FullName,
            trackedUser.Type.ToString(),
            roles,
            permissions,
            mfaAuthenticated,
            setupRequired);

        return new AuthResponse(
            token,
            MapUser(trackedUser),
            roles,
            permissions,
            setupRequired);
    }

    public async Task<AuthResponse> GetCurrentUserAsync(Actor actor, CancellationToken ct = default)
    {
        var user = await db.Users.AsNoTracking()
            .Include(u => u.UserRoles)
            .FirstOrDefaultAsync(u => u.Id == actor.UserId, ct)
            ?? throw new DomainException(401, "auth.user_missing", "The account for this session no longer exists.");

        if (user.Status == UserStatus.Suspended)
        {
            throw new DomainException(403, "auth.account_suspended", "Your account has been suspended. Please contact an administrator.");
        }

        if (user.Status == UserStatus.Deactivated)
        {
            throw new DomainException(403, "auth.account_deactivated", "Your account has been deactivated. Please contact an administrator.");
        }

        if (user.Status == UserStatus.Pending)
        {
            throw new DomainException(403, "auth.account_pending", "Your account is pending activation. Please contact an administrator.");
        }

        if (user.Status != UserStatus.Active)
        {
            throw new DomainException(403, "auth.account_inactive", $"Your account is {user.Status.ToString().ToLowerInvariant()}. Please contact an administrator.");
        }

        var (roles, permissions) = await UserAccessResolver.ResolveAsync(db, user.Id, ct);

        var setupRequired = mfa.IsSetupRequired(user);
        var token = tokenService.CreateAccessToken(
            actor,
            user.FullName,
            user.Type.ToString(),
            roles,
            permissions,
            mfaAuthenticated: false,
            mfaSetupRequired: setupRequired);

        return new AuthResponse(token, MapUser(user), roles, permissions, setupRequired);
    }

public async Task ForgotPasswordAsync(ForgotPasswordRequest request, string? ipAddress, CancellationToken ct = default)
    {
        var phone = PhoneRules.Normalize(request.Phone);

        var user = await db.Users.FirstOrDefaultAsync(u => u.Phone == phone, ct);

        var isTypeMatch = true;
        if (!string.IsNullOrWhiteSpace(request.RequiredType) && user is not null)
        {
            isTypeMatch = string.Equals(user.Type.ToString(), request.RequiredType.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        // Always take the same DB path so timing does not reveal account existence.
        // Delivery still happens over email when one is registered on the account;
        // accounts without an email rely on an administrator reset.
        if (user is not null && isTypeMatch && user.Status == UserStatus.Active && !string.IsNullOrWhiteSpace(user.Email))
        {
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            user.PasswordResetTokenHash = HashToken(token);
            var ttlMinutes = Math.Max(securityOptions.ResetTokenTtlMinutes, 5);
            user.PasswordResetExpiresAtUtc = DateTime.UtcNow.AddMinutes(ttlMinutes);
            user.UpdatedAtUtc = DateTime.UtcNow;

            await db.SaveChangesAsync(ct);

            // Determine appropriate frontend base URL for reset link
            var baseUrl = ResolveResetBaseUrl(request.ClientBaseUrl, user.Type, request.RequiredType);
            var link = $"{baseUrl}/auth/reset-password?phone={Uri.EscapeDataString(phone)}&token={token}";

            var greetingName = string.IsNullOrWhiteSpace(user.FullName) ? "Valued Merchant" : user.FullName.Trim();
            var htmlBody = BuildPasswordResetEmailHtml(greetingName, phone, link, ttlMinutes);

            await emailSender.SendAsync(
                user.Email!,
                "Reset Your AllTech Password",
                htmlBody,
                ct);

            await audit.WriteAsync(
                "auth.password_reset_requested",
                null,
                user.Id,
                nameof(User),
                $"Password reset requested for '{phone}'.",
                ipAddress,
                ct);
            return;
        }

        // No phone (or inactive/no email/type mismatch): burn the same hashing time and stay silent.
        HashToken(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        await audit.WriteAsync(
            "auth.password_reset_requested",
            null,
            null,
            nameof(User),
            $"Password reset requested for unknown/inactive/mismatched phone '{phone}'.",
            ipAddress,
            ct);
    }

    public async Task ResetPasswordAsync(PasswordResetRequest request, CancellationToken ct = default)
    {
        var phone = PhoneRules.Normalize(request.Phone);
        PasswordPolicy.EnsureValid(request.NewPassword);

        var user = await db.Users.FirstOrDefaultAsync(u => u.Phone == phone, ct);

        var tokenHash = HashToken(request.Token ?? string.Empty);
        var expiresAt = user?.PasswordResetExpiresAtUtc;
        var expectedHash = user?.PasswordResetTokenHash;

        var valid = user is not null &&
                    expiresAt.HasValue && expiresAt > DateTime.UtcNow &&
                    !string.IsNullOrEmpty(expectedHash) &&
                    CryptographicOperations.FixedTimeEquals(
                        Encoding.UTF8.GetBytes(expectedHash),
                        Encoding.UTF8.GetBytes(tokenHash));

        if (!valid)
        {
            throw new DomainException(400, "auth.reset_invalid", "This password reset link is invalid or has expired. Please request a new one.");
        }

        user!.PasswordHash = passwordHasher.Hash(request.NewPassword);
        user.MustChangePassword = false;
        user.FailedLoginAttempts = 0;
        user.LockedUntilUtc = null;
        user.PasswordResetTokenHash = null;
        user.PasswordResetExpiresAtUtc = null;
        user.UpdatedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);

await audit.WriteAsync(
            "auth.password_reset_completed",
            null,
            user.Id,
            nameof(User),
            $"Password reset completed for '{phone}' via self-service link.",
            ct: ct);
    }

    public async Task ChangePasswordAsync(Actor actor, ChangePasswordRequest request, CancellationToken ct = default)
    {
        PasswordPolicy.EnsureValid(request.NewPassword);

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == actor.UserId, ct)
            ?? throw new DomainException(401, "auth.user_missing", "The account for this session no longer exists.");

        if (!passwordHasher.Verify(request.CurrentPassword ?? string.Empty, user.PasswordHash))
        {
            await audit.WriteAsync(
                "auth.password_change_failed",
                actor,
                user.Id,
                nameof(User),
                "Password change rejected: current password incorrect.",
                ct: ct);
            throw new DomainException(400, "auth.password_incorrect", "The current password is incorrect.");
        }

        if (passwordHasher.Verify(request.NewPassword ?? string.Empty, user.PasswordHash))
        {
            await audit.WriteAsync(
                "auth.password_change_failed",
                actor,
                user.Id,
                nameof(User),
                "Password change rejected: new password equals the current password.",
                ct: ct);
            throw new DomainException(400, "auth.password_same", "The new password must be different from your current password.");
        }

        // The record property is non-nullable; the `!` silences a flow-analysis
        // false positive only observed on this branch-heavy method.
        user.PasswordHash = passwordHasher.Hash(request.NewPassword!);
        user.MustChangePassword = false;
        user.UpdatedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);

        await audit.WriteAsync(
            "auth.password_changed",
            actor,
            user.Id,
            nameof(User),
            "Password changed by the user.",
            ct: ct);
    }

    public async Task RevokeSessionAsync(string jti, Guid? userId, DateTime expiresAtUtc, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(jti))
        {
            return;
        }

        var exists = await db.RevokedSessions.AnyAsync(r => r.Jti == jti, ct);
        if (!exists)
        {
            db.RevokedSessions.Add(new RevokedSession
            {
                Jti = jti,
                UserId = userId,
                RevokedAtUtc = DateTime.UtcNow,
                ExpiresAtUtc = expiresAtUtc
            });
            await db.SaveChangesAsync(ct);
        }
    }

    public Task<bool> IsSessionRevokedAsync(string jti, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(jti))
        {
            return Task.FromResult(false);
        }

        var now = DateTime.UtcNow;
        return db.RevokedSessions.AsNoTracking().AnyAsync(r => r.Jti == jti && r.ExpiresAtUtc > now, ct);
    }

    public async Task LogoutAsync(Actor actor, string? ipAddress, CancellationToken ct = default)
    {
        await audit.WriteAsync(
            "auth.logout",
            actor,
            actor.UserId,
            nameof(User),
            "User logged out.",
            ipAddress,
            ct);
    }

    private async Task<Role> ResolveMerchantRoleAsync(string? requestedRole, CancellationToken ct)
    {
        var raw = (requestedRole ?? string.Empty).Trim().ToLowerInvariant().Replace(" ", "_");

        string targetCode = raw switch
        {
            "owner" or "merchant_owner" => "merchant_owner",
            "developer" or "merchant_developer" => "merchant_developer",
            "finance" or "merchant_finance" => "merchant_finance",
            "support" or "merchant_support" or "operations" => "merchant_support",
            _ => "merchant_owner"
        };

        string expectedName = targetCode switch
        {
            "merchant_owner" => "Merchant Owner",
            "merchant_finance" => "Merchant Finance",
            "merchant_developer" => "Merchant Developer",
            "merchant_support" => "Merchant Support",
            _ => "Merchant Owner"
        };

        var role = await db.Roles.AsNoTracking().FirstOrDefaultAsync(r =>
            (r.Scope == "merchant" && r.Code == targetCode) ||
            r.Name == expectedName, ct);

        if (role == null)
        {
            role = await db.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Name == "Merchant", ct);
        }

        return role ?? throw new DomainException(500, "role.missing", "Required merchant role was not found in the system catalog.");
    }

    public async Task<MerchantUserRegisteredDto> RegisterMerchantUserAsync(RegisterMerchantUserRequest request, string? ipAddress, CancellationToken ct = default)
    {
        var phone = PhoneRules.RequireValid(request.Phone);
        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim().ToLowerInvariant();
        var fullName = request.FullName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainException(400, "user.name_required", "Contact person / full name is required.");
        }

        PasswordPolicy.EnsureValid(request.Password);

        // 1. Single round-trip projection to check both phone and email conflicts without heavy joins
        var conflictUser = await db.Users.AsNoTracking()
            .Where(u => u.Phone == phone || (email != null && u.Email == email))
            .Select(u => new { u.Id, u.Phone, u.Email, u.FullName, u.Type, u.Status, u.PasswordHash })
            .FirstOrDefaultAsync(ct);

        if (conflictUser is not null)
        {
            if (conflictUser.Phone == phone)
            {
                // If the user already registered as a merchant with this password, recover idempotently
                if (conflictUser.Type == UserType.Merchant && passwordHasher.Verify(request.Password, conflictUser.PasswordHash))
                {
                    var targetRole = await ResolveMerchantRoleAsync(request.Role, ct);
                    var existingUserRole = await db.UserRoles.FirstOrDefaultAsync(ur => ur.UserId == conflictUser.Id, ct);
                    if (existingUserRole != null && existingUserRole.RoleId != targetRole.Id)
                    {
                        existingUserRole.RoleId = targetRole.Id;
                        await db.SaveChangesAsync(ct);
                    }
                    else if (existingUserRole == null)
                    {
                        db.UserRoles.Add(new UserRole { UserId = conflictUser.Id, RoleId = targetRole.Id });
                        await db.SaveChangesAsync(ct);
                    }

                    var roles = await db.UserRoles
                        .AsNoTracking()
                        .Where(ur => ur.UserId == conflictUser.Id)
                        .Select(ur => ur.Role.Name)
                        .ToListAsync(ct);

                    return new MerchantUserRegisteredDto(
                        conflictUser.Id,
                        conflictUser.Phone,
                        conflictUser.Email,
                        conflictUser.FullName,
                        conflictUser.Type.ToString(),
                        conflictUser.Status.ToString(),
                        roles);
                }

                throw new DomainException(409, "user.phone_exists", "A user with this phone number already exists.");
            }

            if (email is not null && conflictUser.Email == email)
            {
                throw new DomainException(409, "user.email_exists", "A user with this email already exists.");
            }
        }

        // 2. Resolve merchant role based on request or default to Merchant Owner
        var assignedRole = await ResolveMerchantRoleAsync(request.Role, ct);

        var user = new User
        {
            Phone = phone,
            Email = email,
            FullName = fullName,
            Type = UserType.Merchant,
            Status = UserStatus.Active,
            PasswordHash = passwordHasher.Hash(request.Password),
            MustChangePassword = false,
            CreatedByUserId = null
        };

        user.UserRoles.Add(new UserRole { RoleId = assignedRole.Id });

        // 3. Atomically enqueue user and audit log to save in a single round-trip
        db.Users.Add(user);
        db.AuditLogs.Add(new AuditLogEntry
        {
            Action = "auth.merchant_registered",
            ActorId = null,
            ActorType = "user",
            ResourceId = user.Id,
            ResourceType = nameof(User),
            NewValues  = $"Merchant self-registered with instant access for phone '{phone}' and role '{assignedRole.Name}'.",
            IpAddress = ipAddress
        });

        await db.SaveChangesAsync(ct);

        return new MerchantUserRegisteredDto(
            user.Id,
            user.Phone,
            user.Email,
            user.FullName,
            user.Type.ToString(),
            user.Status.ToString(),
            [assignedRole.Name]);
    }

    public async Task UpdateMerchantUserRoleAsync(Guid userId, string roleCodeOrName, CancellationToken ct = default)
    {
        var user = await db.Users.Include(u => u.UserRoles).FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new DomainException(404, "user.not_found", "User not found.");

        var targetRole = await ResolveMerchantRoleAsync(roleCodeOrName, ct);

        user.UserRoles.Clear();
        user.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = targetRole.Id });
        user.UpdatedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);
    }

    private static UserDto MapUser(User user)
        => new(
            user.Id,
            user.Phone,
            user.Email,
            user.FullName,
            user.Type,
            user.Status,
            user.CreatedAtUtc,
            user.CreatedByUserId,
            user.LastLoginAtUtc,
            user.MustChangePassword,
            user.UserRoles.Select(ur => ur.RoleId).ToList(),
            user.MfaEnabled);

    private static string HashToken(string token)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static DomainException InvalidCredentials()
        => new(401, "auth.invalid_credentials", "Invalid phone number or password.");

    private string ResolveResetBaseUrl(string? clientBaseUrl, UserType userType, string? requiredType)
    {
        // 1. If client provided its origin, validate against AllowedOrigins allow-list
        if (!string.IsNullOrWhiteSpace(clientBaseUrl) &&
            Uri.TryCreate(clientBaseUrl, UriKind.Absolute, out var clientUri))
        {
            var normalizedClientOrigin = $"{clientUri.Scheme}://{clientUri.Authority}".TrimEnd('/');
            if (securityOptions.AllowedOrigins.Any(allowed =>
                allowed.TrimEnd('/').Equals(normalizedClientOrigin, StringComparison.OrdinalIgnoreCase)))
            {
                return normalizedClientOrigin;
            }
        }

        // 2. If merchant portal or merchant user, use MerchantPublicBaseUrl if configured
        var isMerchant = userType == UserType.Merchant ||
                         string.Equals(requiredType, "Merchant", StringComparison.OrdinalIgnoreCase);

        if (isMerchant && !string.IsNullOrWhiteSpace(securityOptions.MerchantPublicBaseUrl))
        {
            return securityOptions.MerchantPublicBaseUrl.TrimEnd('/');
        }

        // 3. Fallback to default PublicBaseUrl
        return securityOptions.PublicBaseUrl.TrimEnd('/');
    }

    private static string BuildPasswordResetEmailHtml(string fullName, string phone, string resetUrl, int ttlMinutes)
    {
        var year = DateTime.UtcNow.Year;
        return $"""
<!DOCTYPE html>
<html>
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1.0">
  <title>Reset Your ALL-Tech Payment Password</title>
</head>
<body style="margin: 0; padding: 0; background-color: #f5f8fb; font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif; color: #172535;">
  <table width="100%" cellpadding="0" cellspacing="0" style="background-color: #f5f8fb; padding: 40px 16px;">
    <tr>
      <td align="center">
        <table width="100%" cellpadding="0" cellspacing="0" style="max-width: 560px; background-color: #ffffff; border-radius: 14px; overflow: hidden; box-shadow: 0 10px 25px -5px rgba(8, 32, 84, 0.08); border: 1px solid #e2eaf1;">
          <tr>
            <td style="height: 5px; background: linear-gradient(135deg, #082054 0%, #009FB5 100%);"></td>
          </tr>
          <tr>
            <td style="padding: 32px 36px 20px; text-align: center;">
              <div style="font-size: 26px; font-weight: 800; color: #082054; letter-spacing: -0.5px;">
                ALL-Tech Payment
              </div>
              <div style="font-size: 11px; text-transform: uppercase; letter-spacing: 1.5px; color: #009FB5; font-weight: 700; margin-top: 2px;">
                Financial Technology
              </div>
            </td>
          </tr>
          <tr>
            <td style="padding: 10px 36px 36px;">
              <h1 style="margin: 0 0 16px; font-size: 20px; font-weight: 700; color: #082054; text-align: center;">
                Password Reset Request
              </h1>
              <p style="margin: 0 0 16px; font-size: 15px; line-height: 1.6; color: #536476;">
                Hello <strong>{System.Net.WebUtility.HtmlEncode(fullName)}</strong>,
              </p>
              <p style="margin: 0 0 20px; font-size: 15px; line-height: 1.6; color: #536476;">
                We received a request to reset the password for your ALL-Tech Payment Merchant account associated with phone number <strong>{System.Net.WebUtility.HtmlEncode(phone)}</strong>.
              </p>
              <table width="100%" cellpadding="0" cellspacing="0" style="margin: 28px 0;">
                <tr>
                  <td align="center">
                    <a href="{resetUrl}" target="_blank" style="display: inline-block; padding: 14px 32px; background: linear-gradient(135deg, #009FB5 0%, #082054 100%); color: #ffffff; text-decoration: none; font-size: 15px; font-weight: 700; border-radius: 8px; box-shadow: 0 4px 14px rgba(0, 159, 181, 0.4); text-align: center;">
                      Reset Password &rarr;
                    </a>
                  </td>
                </tr>
              </table>
              <div style="background-color: #f8fafc; border-left: 4px solid #009FB5; border-radius: 6px; padding: 14px 16px; margin: 24px 0;">
                <p style="margin: 0; font-size: 13px; line-height: 1.5; color: #536476;">
                  <strong>Note:</strong> This link is single-use and will expire in <strong>{ttlMinutes} minutes</strong>.
                </p>
              </div>
              <p style="margin: 20px 0 8px; font-size: 13px; color: #8496a7; line-height: 1.5;">
                If the button above does not work, copy and paste this link into your browser:
              </p>
              <p style="margin: 0 0 24px; font-size: 12px; line-height: 1.4; word-break: break-all; color: #009FB5;">
                <a href="{resetUrl}" style="color: #009FB5; text-decoration: underline;">{resetUrl}</a>
              </p>
              <hr style="border: none; border-top: 1px solid #e2eaf1; margin: 24px 0;">
              <p style="margin: 0; font-size: 13px; line-height: 1.6; color: #8496a7;">
                <strong>Didn't request this?</strong> If you did not make this request, you can safely ignore this email. Your password will remain unchanged and your account is secure.
              </p>
            </td>
          </tr>
          <tr>
            <td style="padding: 20px 36px 28px; background-color: #f8fafc; border-top: 1px solid #e2eaf1; text-align: center;">
              <p style="margin: 0 0 6px; font-size: 12px; color: #8496a7;">
                &copy; {year} ALL-Tech Payment. All rights reserved.
              </p>
              <p style="margin: 0; font-size: 11px; color: #a0aec0;">
                Addis Ababa, Ethiopia &bull; <a href="mailto:support@alltech.et" style="color: #009FB5; text-decoration: none;">support@alltech.et</a>
              </p>
            </td>
          </tr>
        </table>
      </td>
    </tr>
  </table>
</body>
</html>
""";
    }
}