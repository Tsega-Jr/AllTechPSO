using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using AllTech.Merchants.Implementation.DTOs;
using AllTech.Merchants.Implementation.HttpClients;
using AllTech.Merchants.Implementation.Interfaces;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Merchants.Infrastructure.Models;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;
using AllTech.Shared.Options;
using MerchantModel = AllTech.Merchants.Infrastructure.Models.Merchant;

namespace AllTech.Merchants.Implementation.Services;

public class MerchantUserService(
    MerchantDbContext dbContext,
    IIdentityApiClient identityApiClient,
    ILogger<MerchantUserService> logger,
    SecurityOptions securityOptions) : IMerchantUserService
{
    public async Task<IReadOnlyList<MerchantUserDto>> ListUsersAsync(Guid actorUserId, CancellationToken ct = default)
    {
        var merchant = await ResolveMerchantForActorAsync(actorUserId, ct);

        // Touch current caller's LastLoginAtUtc to keep it accurate
        if (actorUserId != Guid.Empty)
        {
            var caller = await dbContext.MerchantUsers
                .FirstOrDefaultAsync(mu => mu.MerchantId == merchant.Id && mu.UserId == actorUserId, ct);
            if (caller != null)
            {
                caller.LastLoginAtUtc = DateTime.UtcNow;
                await dbContext.SaveChangesAsync(ct);
            }
        }

        var users = await dbContext.MerchantUsers
            .AsNoTracking()
            .Where(mu => mu.MerchantId == merchant.Id)
            .OrderByDescending(mu => mu.CreatedAtUtc)
            .ToListAsync(ct);

        return users.Select(u => MapToDto(u, null)).ToList();
    }

    public async Task<MyPermissionsDto> GetMyEffectivePermissionsAsync(Guid actorUserId, CancellationToken ct = default)
    {
        var merchant = await ResolveMerchantForActorAsync(actorUserId, ct);

        var member = await dbContext.MerchantUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(mu => mu.MerchantId == merchant.Id && mu.UserId == actorUserId && mu.Status == MerchantUserStatus.Active, ct);

        if (member == null)
        {
            var emptyEncrypted = MerchantPermissionsCipher.Encrypt([], actorUserId);
            return new MyPermissionsDto(MerchantUserRole.Developer, emptyEncrypted, null);
        }

        var customPermsLog = await dbContext.MerchantAuditLogs
            .AsNoTracking()
            .Where(al => al.MerchantId == merchant.Id
                         && al.ActionType == "merchant.user_permissions_changed"
                         && al.FieldName == member.Id.ToString())
            .OrderByDescending(al => al.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);

        if (customPermsLog != null && !string.IsNullOrWhiteSpace(customPermsLog.NewValue))
        {
            var customPerms = customPermsLog.NewValue
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(p => AllMerchantPermissions.Contains(p, StringComparer.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (customPerms.Count > 0)
            {
                var encryptedCustom = MerchantPermissionsCipher.Encrypt(customPerms, actorUserId);
                return new MyPermissionsDto(member.Role, encryptedCustom, null);
            }
        }

        var defaultPerms = GetRoleDefaultPermissions(member.Role);
        var encryptedDefault = MerchantPermissionsCipher.Encrypt(defaultPerms, actorUserId);
        return new MyPermissionsDto(member.Role, encryptedDefault, null);
    }

    public async Task<UserPermissionsDto> GetUserPermissionsAsync(
        Guid actorUserId,
        Guid targetMerchantUserId,
        CancellationToken ct = default)
    {
        var merchant = await ResolveMerchantForActorAsync(actorUserId, ct);

        var member = await dbContext.MerchantUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(mu => mu.MerchantId == merchant.Id && mu.Id == targetMerchantUserId, ct)
            ?? throw new DomainException(404, "merchant.user_not_found", "Merchant user not found.");

        var customPermsLog = await dbContext.MerchantAuditLogs
            .AsNoTracking()
            .Where(al => al.MerchantId == merchant.Id
                         && al.ActionType == "merchant.user_permissions_changed"
                         && al.FieldName == member.Id.ToString())
            .OrderByDescending(al => al.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);

        IReadOnlyList<string> effectivePerms;
        if (customPermsLog != null && !string.IsNullOrWhiteSpace(customPermsLog.NewValue))
        {
            var customPerms = customPermsLog.NewValue
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(p => AllMerchantPermissions.Contains(p, StringComparer.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            effectivePerms = customPerms.Count > 0 ? customPerms : GetRoleDefaultPermissions(member.Role);
        }
        else
        {
            effectivePerms = GetRoleDefaultPermissions(member.Role);
        }

        var encrypted = MerchantPermissionsCipher.Encrypt(effectivePerms, actorUserId);
        return new UserPermissionsDto(member.Id, member.Role, encrypted);
    }

    public async Task<MerchantUserDto> InviteUserAsync(
        Guid actorUserId,
        string? actorEmail,
        string? ipAddress,
        InviteMerchantUserRequest request,
        CancellationToken ct = default)
    {
        var merchant = await ResolveMerchantForActorAsync(actorUserId, ct);
        if (request.Role == MerchantUserRole.Owner)
        {
            throw new DomainException(400, "merchant.cannot_invite_owner", "Inviting an Owner is not permitted. Each merchant has exactly one Owner.");
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();

        var existing = await dbContext.MerchantUsers
            .FirstOrDefaultAsync(mu => mu.MerchantId == merchant.Id && mu.Email == normalizedEmail, ct);

        if (existing != null && existing.Status == MerchantUserStatus.Active)
        {
            throw new DomainException(409, "merchant.user_already_member", "A user with this email is already an active member of this merchant.");
        }

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var expiresAt = DateTime.UtcNow.AddDays(7);
        MerchantUser targetUser;

        if (existing != null)
        {
            // Re-invite / renew expired or disabled invite
            existing.Role = request.Role;
            existing.FullName = request.FullName?.Trim() ?? existing.FullName;
            existing.Status = MerchantUserStatus.Invited;
            existing.InvitationToken = token;
            existing.InvitationExpiresAtUtc = expiresAt;
            existing.InvitedByUserId = actorUserId != Guid.Empty ? actorUserId : null;
            existing.UpdatedAtUtc = DateTime.UtcNow;
            targetUser = existing;
        }
        else
        {
            targetUser = new MerchantUser
            {
                MerchantId = merchant.Id,
                OrganizationId = merchant.OrganizationId,
                Email = normalizedEmail,
                FullName = request.FullName?.Trim(),
                Role = request.Role,
                Status = MerchantUserStatus.Invited,
                InvitationToken = token,
                InvitationExpiresAtUtc = expiresAt,
                InvitedByUserId = actorUserId != Guid.Empty ? actorUserId : null,
                CreatedAtUtc = DateTime.UtcNow
            };
            dbContext.MerchantUsers.Add(targetUser);
        }

        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchant.Id,
            ActorUserId = actorUserId != Guid.Empty ? actorUserId : null,
            ActorEmail = actorEmail ?? "system@alltech.et",
            ActionType = "merchant.user_invited",
            FieldName = "Status",
            OldValue = existing?.Status.ToString(),
            NewValue = $"Invited ({request.Role}) - {normalizedEmail}",
            IpAddress = ipAddress,
            Reason = $"Invited as {request.Role}",
            CreatedAtUtc = DateTime.UtcNow
        });

        await dbContext.SaveChangesAsync(ct);
        return MapToDto(targetUser);
    }

    public async Task<MerchantUserDto> ChangeRoleAsync(
        Guid actorUserId,
        Guid targetMerchantUserId,
        ChangeMerchantUserRoleRequest request,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var merchant = await ResolveMerchantForActorAsync(actorUserId, ct);

        var target = await dbContext.MerchantUsers
            .FirstOrDefaultAsync(mu => mu.Id == targetMerchantUserId && mu.MerchantId == merchant.Id, ct)
            ?? throw new DomainException(404, "merchant.user_not_found", "Merchant user not found.");

        if (request.Role == MerchantUserRole.Owner)
        {
            throw new DomainException(400, "merchant.cannot_assign_owner", "Assigning the Owner role is not permitted. Each merchant has exactly one Owner.");
        }

        if (target.Role == MerchantUserRole.Owner)
        {
            throw new DomainException(400, "merchant.cannot_change_owner_role", "The Owner role cannot be changed.");
        }

        if (target.Role == request.Role)
        {
            return MapToDto(target);
        }

        // Prevent demoting the last active Owner
        if (target.Role == MerchantUserRole.Owner && request.Role != MerchantUserRole.Owner)
        {
            var otherOwners = await dbContext.MerchantUsers
                .CountAsync(mu => mu.MerchantId == merchant.Id
                                  && mu.Role == MerchantUserRole.Owner
                                  && mu.Status == MerchantUserStatus.Active
                                  && mu.Id != target.Id, ct);

            if (otherOwners == 0)
            {
                throw new DomainException(400, "merchant.last_owner", "Cannot change role of the last active Owner. Designate another Owner first.");
            }
        }

        var oldRole = target.Role;
        var wasActive = target.Status == MerchantUserStatus.Active;
        target.Role = request.Role;
        target.IsHead = false;
        target.UpdatedAtUtc = DateTime.UtcNow;

        // Sync with Identity module roles if user is already registered in Identity
        if (target.UserId.HasValue)
        {
            try
            {
                await identityApiClient.UpdateMerchantUserRoleAsync(target.UserId.Value, request.Role.ToString(), ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not sync role change to Identity module for UserId {UserId}", target.UserId);
            }
        }

        var newRoleDefaults = GetRoleDefaultPermissions(request.Role);

        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchant.Id,
            ActorUserId = actorUserId != Guid.Empty ? actorUserId : null,
            ActorEmail = target.Email,
            ActionType = "merchant.user_role_changed",
            FieldName = "Role",
            OldValue = oldRole.ToString(),
            NewValue = request.Role.ToString(),
            IpAddress = ipAddress,
            Reason = $"Role changed from {oldRole} to {request.Role}",
            CreatedAtUtc = DateTime.UtcNow
        });

        // Reset permissions to new role defaults so the user immediately gets the updated role permissions
        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchant.Id,
            ActorUserId = actorUserId != Guid.Empty ? actorUserId : null,
            ActorEmail = target.Email,
            ActionType = "merchant.user_permissions_changed",
            FieldName = target.Id.ToString(),
            OldValue = null,
            NewValue = string.Join(",", newRoleDefaults),
            IpAddress = ipAddress,
            Reason = $"Role changed to {request.Role}; reset to {request.Role} default permissions",
            CreatedAtUtc = DateTime.UtcNow
        });

        await dbContext.SaveChangesAsync(ct);
        if (wasActive)
        {
            await SyncDepartmentHeadOnMemberChangeAsync(merchant.Id, oldRole, ct);
            await SyncDepartmentHeadOnMemberChangeAsync(merchant.Id, request.Role, ct);
        }

        return MapToDto(target, newRoleDefaults);
    }

    public async Task<MerchantUserDto> ChangePermissionsAsync(
        Guid actorUserId,
        Guid targetMerchantUserId,
        IReadOnlyList<string> permissions,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var merchant = await ResolveMerchantForActorAsync(actorUserId, ct);

        var target = await dbContext.MerchantUsers
            .FirstOrDefaultAsync(mu => mu.Id == targetMerchantUserId && mu.MerchantId == merchant.Id, ct)
            ?? throw new DomainException(404, "merchant.user_not_found", "Merchant user not found.");

        target.UpdatedAtUtc = DateTime.UtcNow;

        var allowedPerms = (permissions ?? [])
            .Where(p => AllMerchantPermissions.Contains(p, StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (allowedPerms.Count == 0)
        {
            allowedPerms = GetRoleDefaultPermissions(target.Role).ToList();
        }

        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchant.Id,
            ActorUserId = actorUserId != Guid.Empty ? actorUserId : null,
            ActorEmail = target.Email,
            ActionType = "merchant.user_permissions_changed",
            FieldName = target.Id.ToString(),
            OldValue = null,
            NewValue = string.Join(",", allowedPerms),
            IpAddress = ipAddress,
            Reason = $"Owner updated permissions ({allowedPerms.Count} assigned)",
            CreatedAtUtc = DateTime.UtcNow
        });

        await dbContext.SaveChangesAsync(ct);
        return MapToDto(target, null);
    }

    public async Task<MerchantUserDto> RevokeUserAsync(
        Guid actorUserId,
        Guid targetMerchantUserId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var merchant = await ResolveMerchantForActorAsync(actorUserId, ct);

        var target = await dbContext.MerchantUsers
            .FirstOrDefaultAsync(mu => mu.Id == targetMerchantUserId && mu.MerchantId == merchant.Id, ct)
            ?? throw new DomainException(404, "merchant.user_not_found", "Merchant user not found.");

        if (target.Role == MerchantUserRole.Owner)
        {
            throw new DomainException(400, "merchant.cannot_revoke_owner", "The Owner cannot be revoked. Each merchant must have exactly one Owner.");
        }


        var wasActive = target.Status == MerchantUserStatus.Active;
        var oldStatus = target.Status;
        target.Status = MerchantUserStatus.Disabled;
        target.IsHead = false;
        target.InvitationToken = null;
        target.InvitationExpiresAtUtc = null;
        target.UpdatedAtUtc = DateTime.UtcNow;

        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchant.Id,
            ActorUserId = actorUserId != Guid.Empty ? actorUserId : null,
            ActorEmail = target.Email,
            ActionType = "merchant.user_revoked",
            FieldName = "Status",
            OldValue = oldStatus.ToString(),
            NewValue = MerchantUserStatus.Disabled.ToString(),
            IpAddress = ipAddress,
            Reason = "User access or invitation was revoked.",
            CreatedAtUtc = DateTime.UtcNow
        });

        await dbContext.SaveChangesAsync(ct);

        if (wasActive)
        {
            await SyncDepartmentHeadOnMemberChangeAsync(merchant.Id, target.Role, ct);
        }

        return MapToDto(target);
    }

    public async Task<MerchantUserDto> ActivateUserAsync(
        Guid actorUserId,
        Guid targetMerchantUserId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var merchant = await ResolveMerchantForActorAsync(actorUserId, ct);

        var target = await dbContext.MerchantUsers
            .FirstOrDefaultAsync(mu => mu.Id == targetMerchantUserId && mu.MerchantId == merchant.Id, ct)
            ?? throw new DomainException(404, "merchant.user_not_found", "Merchant user not found.");

        if (target.Status == MerchantUserStatus.Active)
        {
            throw new DomainException(400, "merchant.user_already_active", "This user is already active.");
        }

        if (target.Status != MerchantUserStatus.Disabled)
        {
            throw new DomainException(400, "merchant.user_not_disabled", "Only disabled users can be activated.");
        }

        var oldStatus = target.Status;
        target.Status = MerchantUserStatus.Active;
        target.UpdatedAtUtc = DateTime.UtcNow;

        // If the user was never registered (e.g. revoked before completing invitation),
        // supply a renewed invitation token so they can complete identity registration if needed.
        if (!target.UserId.HasValue)
        {
            target.InvitationToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            target.InvitationExpiresAtUtc = DateTime.UtcNow.AddDays(7);
        }

        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchant.Id,
            ActorUserId = actorUserId != Guid.Empty ? actorUserId : null,
            ActorEmail = target.Email,
            ActionType = "merchant.user_activated",
            FieldName = "Status",
            OldValue = oldStatus.ToString(),
            NewValue = MerchantUserStatus.Active.ToString(),
            IpAddress = ipAddress,
            Reason = "User access was reactivated by merchant administrator.",
            CreatedAtUtc = DateTime.UtcNow
        });

        await dbContext.SaveChangesAsync(ct);

        // Re-evaluate department head rules: if this is now the only active member in the department, designate as head
        await SyncDepartmentHeadOnMemberChangeAsync(merchant.Id, target.Role, ct);

        return MapToDto(target);
    }

    public async Task<ValidateInvitationResponse> ValidateInvitationAsync(string token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new DomainException(400, "merchant.token_required", "Invitation token is required.");
        }

        var user = await dbContext.MerchantUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(mu => mu.InvitationToken == token && (mu.Status == MerchantUserStatus.Invited || (mu.Status == MerchantUserStatus.Active && mu.UserId == null)), ct);

        if (user == null || (user.InvitationExpiresAtUtc.HasValue && user.InvitationExpiresAtUtc.Value < DateTime.UtcNow))
        {
            throw new DomainException(404, "merchant.invitation_invalid", "This invitation link is invalid or has expired. Please request a new invite.");
        }

        var merchantName = "Merchant Portal";
        if (user.MerchantId.HasValue)
        {
            var merchant = await dbContext.Merchants
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.Id == user.MerchantId.Value, ct);
            if (merchant != null)
            {
                merchantName = merchant.TradingName ?? merchant.Name;
            }
        }

        return new ValidateInvitationResponse(user.Email, user.Role, merchantName, user.FullName);
    }

    public async Task<MerchantUserDto> AcceptInvitationAsync(
        AcceptMerchantInviteRequest request,
        string? ipAddress,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Token))
        {
            throw new DomainException(400, "merchant.token_required", "Invitation token is required.");
        }

        var user = await dbContext.MerchantUsers
            .FirstOrDefaultAsync(mu => mu.InvitationToken == request.Token && (mu.Status == MerchantUserStatus.Invited || (mu.Status == MerchantUserStatus.Active && mu.UserId == null)), ct);

        if (user == null || (user.InvitationExpiresAtUtc.HasValue && user.InvitationExpiresAtUtc.Value < DateTime.UtcNow))
        {
            throw new DomainException(404, "merchant.invitation_invalid", "This invitation link is invalid or has expired.");
        }

        var phone = DataMaskingHelper.DecodeBase64OrPlain(request.Phone).Trim();
        var fullName = request.FullName.Trim();

        // 1. Register or idempotent recovery in Identity module via API with the assigned role
        var password = DataMaskingHelper.DecodeBase64OrPlain(request.Password);
        var identityUser = await identityApiClient.RegisterMerchantUserAsync(
            phone,
            user.Email,
            fullName,
            password,
            user.Role.ToString(),
            ct);

        // 3. Activate MerchantUser
        user.UserId = identityUser.Id;
        user.FullName = fullName;
        user.Phone = phone;
        user.Status = MerchantUserStatus.Active;
        user.InvitationToken = null;
        user.InvitationExpiresAtUtc = null;
        user.LastLoginAtUtc = DateTime.UtcNow;
        user.UpdatedAtUtc = DateTime.UtcNow;

        if (user.MerchantId.HasValue)
        {
            dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
            {
                MerchantId = user.MerchantId.Value,
                ActorUserId = identityUser.Id,
                ActorEmail = user.Email,
                ActionType = "merchant.user_accepted_invite",
                FieldName = "Status",
                OldValue = MerchantUserStatus.Invited.ToString(),
                NewValue = MerchantUserStatus.Active.ToString(),
                IpAddress = ipAddress,
                Reason = "Accepted invitation and activated merchant portal access.",
                CreatedAtUtc = DateTime.UtcNow
            });
        }

        await dbContext.SaveChangesAsync(ct);

        if (user.MerchantId.HasValue)
        {
            await SyncDepartmentHeadOnMemberChangeAsync(user.MerchantId.Value, user.Role, ct);
        }

        return MapToDto(user);
    }

    public async Task<MerchantUserDto> SetDepartmentHeadAsync(
        Guid actorUserId,
        Guid targetMerchantUserId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var merchant = await ResolveMerchantForActorAsync(actorUserId, ct);

        // Verify caller role if a matching merchant user record exists
        var caller = await dbContext.MerchantUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(mu => mu.UserId == actorUserId
                                       && (mu.MerchantId == merchant.Id || mu.OrganizationId == merchant.OrganizationId)
                                       && mu.Status == MerchantUserStatus.Active, ct);

        if (caller != null && caller.Role != MerchantUserRole.Owner)
        {
            throw new DomainException(403, "merchant.owner_only", "Only the merchant Owner can assign a Department Head.");
        }

        var strategy = dbContext.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            dbContext.ChangeTracker.Clear();

            var target = await dbContext.MerchantUsers
                .FirstOrDefaultAsync(mu => mu.Id == targetMerchantUserId && mu.MerchantId == merchant.Id, ct)
                ?? throw new DomainException(404, "merchant.user_not_found", "Merchant user not found.");

            if (target.Status != MerchantUserStatus.Active)
            {
                throw new DomainException(400, "merchant.user_not_active", "Only active team members can be designated as Department Head.");
            }

            if (target.Role == MerchantUserRole.Owner)
            {
                throw new DomainException(400, "merchant.invalid_role", "The Owner cannot be assigned as a Department Head.");
            }

            if (target.IsHead)
            {
                return MapToDto(target);
            }

            // Use transaction to ensure demotion executes and saves before promotion
            // preventing unique constraint collision on (MerchantId, Role, IsHead) during EF Core batching
            await using var tx = await dbContext.Database.BeginTransactionAsync(ct);

            // 1. Demote any existing heads in the same department
            var existingHeads = await dbContext.MerchantUsers
                .Where(mu => mu.MerchantId == merchant.Id
                             && mu.Role == target.Role
                             && mu.IsHead
                             && mu.Id != target.Id)
                .ToListAsync(ct);

            if (existingHeads.Count > 0)
            {
                foreach (var currentHead in existingHeads)
                {
                    currentHead.IsHead = false;
                    currentHead.UpdatedAtUtc = DateTime.UtcNow;

                    dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
                    {
                        MerchantId = merchant.Id,
                        ActorUserId = actorUserId != Guid.Empty ? actorUserId : null,
                        ActorEmail = caller?.Email ?? "owner@alltech.et",
                        ActionType = "merchant.department_head_demoted",
                        FieldName = "IsHead",
                        OldValue = "true",
                        NewValue = "false",
                        IpAddress = ipAddress,
                        Reason = $"Replaced by {target.FullName ?? target.Email} as Head of {target.Role}",
                        CreatedAtUtc = DateTime.UtcNow
                    });
                }

                // Save demotions first so IsHead is cleared in DB before assigning target
                await dbContext.SaveChangesAsync(ct);
            }

            // 2. Promote target as new Department Head
            target.IsHead = true;
            target.UpdatedAtUtc = DateTime.UtcNow;

            dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
            {
                MerchantId = merchant.Id,
                ActorUserId = actorUserId != Guid.Empty ? actorUserId : null,
                ActorEmail = caller?.Email ?? "owner@alltech.et",
                ActionType = "merchant.department_head_assigned",
                FieldName = "IsHead",
                OldValue = "false",
                NewValue = "true",
                IpAddress = ipAddress,
                Reason = $"Designated as Head of {target.Role} by Owner",
                CreatedAtUtc = DateTime.UtcNow
            });

            await dbContext.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return MapToDto(target);
        });
    }

    private async Task SyncDepartmentHeadOnMemberChangeAsync(
        Guid merchantId,
        MerchantUserRole role,
        CancellationToken ct)
    {
        if (role == MerchantUserRole.Owner)
        {
            return;
        }

        var activeDepartmentUsers = await dbContext.MerchantUsers
            .Where(mu => mu.MerchantId == merchantId
                         && mu.Role == role
                         && mu.Status == MerchantUserStatus.Active)
            .ToListAsync(ct);

        if (activeDepartmentUsers.Count == 0)
        {
            return;
        }

        // Rule: If a department has only one active user, automatically designate that user as the department Head.
        if (activeDepartmentUsers.Count == 1)
        {
            var soleUser = activeDepartmentUsers[0];
            if (!soleUser.IsHead)
            {
                soleUser.IsHead = true;
                soleUser.UpdatedAtUtc = DateTime.UtcNow;
                await dbContext.SaveChangesAsync(ct);
            }
            return;
        }

        // Rule: When additional users are added (Count > 1):
        // Keep the existing Head unchanged.
        // If no active head exists: DO NOT auto-assign. Leave without head until Owner manually assigns one.
        // Also defensively ensure no multiple heads exist:
        var heads = activeDepartmentUsers.Where(u => u.IsHead).ToList();
        if (heads.Count > 1)
        {
            for (var i = 1; i < heads.Count; i++)
            {
                heads[i].IsHead = false;
                heads[i].UpdatedAtUtc = DateTime.UtcNow;
            }
            await dbContext.SaveChangesAsync(ct);
        }
    }

    private async Task<MerchantModel> ResolveMerchantForActorAsync(Guid actorUserId, CancellationToken ct)
    {
        if (actorUserId != Guid.Empty)
        {
            var merchantUser = await dbContext.MerchantUsers
                .AsNoTracking()
                .Where(mu => mu.UserId == actorUserId && mu.MerchantId.HasValue && mu.Status == MerchantUserStatus.Active)
                .OrderByDescending(mu => mu.CreatedAtUtc)
                .FirstOrDefaultAsync(ct);

            if (merchantUser?.MerchantId != null)
            {
                var merchantById = await dbContext.Merchants
                    .FirstOrDefaultAsync(m => m.Id == merchantUser.MerchantId.Value, ct);

                if (merchantById != null)
                {
                    return merchantById;
                }
            }
        }

        throw new DomainException(404, "merchant.not_found", "No active merchant association found for this user.");
    }

    private MerchantUserDto MapToDto(MerchantUser u, IReadOnlyList<string>? permissions = null)
    {
        string? inviteLink = null;
        if ((u.Status == MerchantUserStatus.Invited || u.UserId == null) && !string.IsNullOrWhiteSpace(u.InvitationToken))
        {
            inviteLink = BuildInviteLink(u.InvitationToken, u.Email);
        }

        return new MerchantUserDto(
            u.Id,
            u.MerchantId ?? Guid.Empty,
            u.UserId,
            u.Email,
            u.FullName,
            u.Phone,
            u.Role,
            u.Status,
            u.IsHead,
            u.LastLoginAtUtc,
            u.CreatedAtUtc,
            inviteLink,
            permissions);
    }

    private string BuildInviteLink(string token, string email)
    {
        var baseUrl = securityOptions.PublicBaseUrl?.TrimEnd('/');
        if (string.IsNullOrWhiteSpace(baseUrl) || baseUrl.Contains("<your-admin-host>") || baseUrl.Contains('<') || baseUrl.Contains('>'))
        {
            baseUrl = "http://localhost:7073";
        }
        return $"{baseUrl}/auth/accept-invite?token={Uri.EscapeDataString(token)}&email={Uri.EscapeDataString(email)}";
    }

    private static readonly string[] DeveloperPermissions =
    [
        "merchant.apilogs.view",
        "merchant.sandbox.view",
        "merchant.sandbox.manage",
        "merchant.sandbox.use",
        "merchant.apikeys.view",
        "merchant.apikeys.manage",
        "merchant.webhooks.view",
        "merchant.webhooks.manage"
    ];

    private static readonly string[] FinancePermissions =
    [
        "merchant.reports.view",
        "merchant.reports.manage",
        "merchant.settlements.view",
        "merchant.settlements.manage",
        "merchant.settlement_account.manage",
        "merchant.transactions.view",
        "merchant.transactions.manage",
        "merchant.refunds.view",
        "merchant.refunds.manage",
        "merchant.refunds.request",
        "merchant.customers.view",
        "merchant.customers.manage",
        "merchant.paymentlinks.view",
        "merchant.paymentlinks.manage"
    ];

    private static readonly string[] SupportPermissions =
    [
        "merchant.dashboard.view",
        "merchant.transactions.view",
        "merchant.refunds.view",
        "merchant.customers.view",
        "merchant.reports.view",
        "merchant.settlements.view",
        "merchant.paymentlinks.view",
        "merchant.apikeys.view",
        "merchant.webhooks.view",
        "merchant.apilogs.view",
        "merchant.sandbox.view",
        "merchant.sandbox.use",
        "merchant.users.view",
        "merchant.settings.view"
    ];

    private static readonly string[] AllMerchantPermissions =
    [
        "merchant.dashboard.view", "merchant.dashboard.manage",
        "merchant.transactions.view", "merchant.transactions.manage",
        "merchant.refunds.view", "merchant.refunds.manage", "merchant.refunds.request",
        "merchant.settlements.view", "merchant.settlements.manage", "merchant.settlement_account.manage",
        "merchant.reports.view", "merchant.reports.manage",
        "merchant.customers.view", "merchant.customers.manage",
        "merchant.users.view", "merchant.users.manage",
        "merchant.apikeys.view", "merchant.apikeys.manage",
        "merchant.webhooks.view", "merchant.webhooks.manage",
        "merchant.apilogs.view",
        "merchant.sandbox.view", "merchant.sandbox.manage", "merchant.sandbox.use",
        "merchant.settings.view", "merchant.settings.manage", "merchant.kyc.manage",
        "merchant.paymentlinks.view", "merchant.paymentlinks.manage"
    ];

    private static IReadOnlyList<string> GetRoleDefaultPermissions(MerchantUserRole role) => role switch
    {
        MerchantUserRole.Owner => AllMerchantPermissions,
        MerchantUserRole.Finance => FinancePermissions,
        MerchantUserRole.Developer => DeveloperPermissions,
        MerchantUserRole.Support => SupportPermissions,
        _ => []
    };

    private static IReadOnlyList<string> FilterPermissionsForRole(MerchantUserRole role, IEnumerable<string>? permissions)
    {
        if (permissions == null) return GetRoleDefaultPermissions(role);

        var allowed = role switch
        {
            MerchantUserRole.Owner => (IReadOnlyCollection<string>)AllMerchantPermissions,
            MerchantUserRole.Finance => FinancePermissions,
            MerchantUserRole.Developer => DeveloperPermissions,
            MerchantUserRole.Support => SupportPermissions,
            _ => []
        };

        var filtered = permissions
            .Where(p => allowed.Contains(p, StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return filtered.Count > 0 ? filtered : GetRoleDefaultPermissions(role);
    }
}
