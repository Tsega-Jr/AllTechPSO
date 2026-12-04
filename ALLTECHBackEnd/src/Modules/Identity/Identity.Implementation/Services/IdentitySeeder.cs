using AllTech.Shared.Http;
using Microsoft.EntityFrameworkCore;
using AllTech.Identity.Infrastructure.Models;
using AllTech.Identity.Infrastructure.DataContexts;
using AllTech.Identity.Infrastructure.Enums;
using AllTech.Identity.Implementation.Interfaces;
using AllTech.Identity.Implementation.Options;

namespace AllTech.Identity.Implementation.Services;

/// <summary>
/// Idempotent bootstrap for the default permission catalog, system roles and the
/// initial Super Admin account. Safe to run on every startup.
/// </summary>
public static class IdentitySeeder
{
    private static readonly (string Code, string Module, string Description)[] DefaultPermissions =
    [
        ("dashboard.view", "dashboard", "View the admin dashboard"),
        ("users.view", "users", "View users"),
        ("users.create", "users", "Create users"),
        ("users.edit", "users", "Edit user details"),
        ("users.delete", "users", "Delete users"),
        ("users.manageRoles", "users", "Assign roles to users"),
        ("users.resetPassword", "users", "Reset user passwords"),
        ("roles.view", "roles", "View roles"),
        ("roles.create", "roles", "Create roles"),
        ("roles.edit", "roles", "Edit roles"),
        ("roles.delete", "roles", "Delete roles"),
        ("roles.managePermissions", "roles", "Manage role permissions"),
        ("permissions.view", "permissions", "View permission catalog"),
        ("permissions.create", "permissions", "Create new permission definitions"),
        ("permissions.edit", "permissions", "Edit permission definitions"),
        ("permissions.delete", "permissions", "Delete custom permission definitions"),
        ("merchants.view", "merchants", "View merchants"),
        ("merchants.edit", "merchants", "Edit merchants"),
        ("merchants.approve", "merchants", "Approve merchant onboarding"),
        ("merchants.manage", "merchants", "Manage merchant configuration"),
        ("payments.view", "payments", "View payments"),
        ("payments.refund", "payments", "Issue refunds"),
        ("payments.manage", "payments", "Manage payments"),
        ("providers.view", "providers", "View payment providers"),
        ("providers.configure", "providers", "Configure payment providers"),
        ("integration.view", "integrations", "View integrations"),
        ("integration.manage", "integrations", "Manage integrations"),
        ("settlement.view", "settlements", "View settlements"),
        ("settlement.manage", "settlements", "Manage settlements"),
        ("reports.view", "reports", "View reports"),
        ("audit.view", "audits", "View audit log"),
        ("system_settings.view", "system", "View system settings"),
        ("system_settings.edit", "system", "Edit system settings"),
        ("system_settings.delete", "system", "Delete system settings"),
        ("feature_flags.view", "system", "View feature flags"),
        ("feature_flags.create", "system", "Create feature flags"),
        ("feature_flags.edit", "system", "Edit feature flags"),
        ("feature_flags.delete", "system", "Delete feature flags"),
        ("configuration.view", "system", "View configuration versions"),
        ("configuration.create", "system", "Create configuration versions"),
        ("configuration.edit", "system", "Edit configuration versions"),
        ("configuration.approve", "system", "Approve configuration versions"),
        ("operational_alerts.view", "system", "View operational alerts"),
        ("operational_alerts.manage", "system", "Manage operational alerts"),
        ("audit.read", "audits", "View audit log (alias)"),
        ("settings.update", "system", "Update system settings (alias)"),

        // Merchant Portal Permissions (Scoped for Merchant Team Members)
        ("merchant.dashboard.view", "merchant_dashboard", "View merchant business analytics dashboard"),
        ("merchant.dashboard.manage", "merchant_dashboard", "Manage dashboard configurations"),
        ("merchant.transactions.view", "merchant_transactions", "View merchant transactions and payment details"),
        ("merchant.transactions.manage", "merchant_transactions", "Manage transactions and payment actions"),
        ("merchant.refunds.view", "merchant_refunds", "View merchant refund requests and history"),
        ("merchant.refunds.manage", "merchant_refunds", "Submit and execute customer refunds"),
        ("merchant.refunds.request", "merchant_refunds", "Submit and execute customer refunds (legacy alias)"),
        ("merchant.settlements.view", "merchant_settlements", "View settlement balances and payout disbursements"),
        ("merchant.settlements.manage", "merchant_settlements", "Request payouts and manage settlement accounts"),
        ("merchant.payouts.request", "merchant_settlements", "Initiate manual balance withdrawals and payout disbursements (alias)"),
        ("merchant.settlement_account.manage", "merchant_settlements", "Manage commercial bank account for disbursements (legacy alias)"),
        ("merchant.reports.view", "merchant_reports", "View financial and reconciliation reports"),
        ("merchant.reports.manage", "merchant_reports", "Generate and schedule financial reports"),        ("merchant.customers.view", "merchant_customers", "View customer records and transaction profiles"),
        ("merchant.customers.manage", "merchant_customers", "Manage customer profiles and data"),
        ("merchant.users.view", "merchant_users", "View merchant team members"),
        ("merchant.users.manage", "merchant_users", "Invite, change roles, and revoke merchant team members"),
        ("merchant.apikeys.view", "merchant_developer", "View active public and masked secret API keys"),
        ("merchant.apikeys.manage", "merchant_developer", "Generate, regenerate, and rotate API keys"),
        ("merchant.webhooks.view", "merchant_developer", "View webhook endpoints and delivery logs"),
        ("merchant.webhooks.manage", "merchant_developer", "Configure webhook endpoints and event subscriptions"),
        ("merchant.apilogs.view", "merchant_developer", "Inspect developer API request and error logs"),
        ("merchant.sandbox.view", "merchant_developer", "View developer sandbox simulator"),
        ("merchant.sandbox.manage", "merchant_developer", "Execute sandbox tests and reset simulator data"),
        ("merchant.sandbox.use", "merchant_developer", "Use developer sandbox and simulate payment events (legacy alias)"),
        ("merchant.settings.view", "merchant_settings", "View merchant settings and store profile"),
        ("merchant.settings.manage", "merchant_settings", "Manage merchant notification matrix and preferences"),
        ("merchant.kyc.manage", "merchant_account", "View and upload business KYC/KYB compliance documents"),
        ("merchant.paymentlinks.view", "merchant_paymentlinks", "View shareable payment links"),
        ("merchant.paymentlinks.manage", "merchant_paymentlinks", "Create, share, and disable payment links"),
    ];

    private static readonly (string Scope, string Code, string Name, string Description, bool IsSystem, string[] Permissions)[] DefaultRoles =
    [
        ("platform", "super_admin", "Super Admin", "Full access to every AllTech capability.", true, DefaultPermissions.Select(p => p.Code).ToArray()),
        ("platform", "administrator", "Administrator", "Operational administration of the platform.", true,
            ["dashboard.view", "users.view", "users.create", "users.edit", "users.delete", "users.manageRoles", "users.resetPassword",
             "roles.view", "roles.create", "roles.edit", "roles.delete", "roles.managePermissions", "permissions.view",
             "permissions.create", "permissions.edit", "permissions.delete",
             "merchants.view", "merchants.edit", "merchants.approve", "merchants.manage",
             "payments.view", "payments.refund", "payments.manage", "providers.view",
             "integration.view", "integration.manage", "settlement.view", "settlement.manage",
             "reports.view", "audit.view"]),
        ("platform", "support", "Support", "Customer support and read access.", true,
            ["dashboard.view", "users.view", "merchants.view", "merchants.edit", "payments.view", "reports.view", "audit.view"]),
        ("platform", "finance", "Finance", "Payments, settlements and reporting.", true,
            ["dashboard.view", "payments.view", "payments.refund", "settlement.view", "settlement.manage", "reports.view"]),
        ("platform", "compliance", "Compliance", "Merchant vetting and audit oversight.", true,
            ["dashboard.view", "merchants.view", "merchants.edit", "merchants.approve", "audit.view", "reports.view"]),
        ("platform", "developer", "Developer", "Integration and sandbox tooling.", true,
            ["dashboard.view", "integration.view", "integration.manage", "payments.view"]),
        ("platform", "merchant", "Merchant", "Self-service access for merchants.", true,
            ["dashboard.view", "payments.view", "settlement.view", "integration.view",
             "merchant.dashboard.view", "merchant.transactions.view", "merchant.refunds.view", "merchant.settlements.view", "merchant.reports.view",
             "merchant.paymentlinks.view", "merchant.paymentlinks.manage"]),
        ("platform", "read_only", "Read Only", "Read-only visibility across the platform.", true,
            ["dashboard.view", "users.view", "roles.view", "permissions.view", "merchants.view",
             "payments.view", "providers.view", "integration.view", "settlement.view", "reports.view", "audit.view"]),

        // --- Required Merchant Roles (Configurable by Admin) ---
        ("merchant", "merchant_owner", "Merchant Owner", "Dashboard, team, store settings, KYC, transactions", true,
            ["merchant.dashboard.view", "merchant.dashboard.manage",
             "merchant.transactions.view", "merchant.transactions.manage",
             "merchant.refunds.view", "merchant.refunds.manage", "merchant.refunds.request",
             "merchant.settlements.view", "merchant.settlements.manage", "merchant.payouts.request", "merchant.settlement_account.manage",
             "merchant.reports.view", "merchant.reports.manage",
             "merchant.customers.view", "merchant.customers.manage",
             "merchant.users.view", "merchant.users.manage",
             "merchant.apikeys.view", "merchant.apikeys.manage",
             "merchant.webhooks.view", "merchant.webhooks.manage",
             "merchant.apilogs.view",
             "merchant.sandbox.view", "merchant.sandbox.manage", "merchant.sandbox.use",
             "merchant.settings.view", "merchant.settings.manage", "merchant.kyc.manage",             "merchant.paymentlinks.view", "merchant.paymentlinks.manage",
             "dashboard.view", "payments.view", "settlement.view", "integration.view"]),

        ("merchant", "merchant_finance", "Merchant Finance", "Dashboard, balance, bank accounts, refunds, reports", true,
            ["merchant.dashboard.view",
             "merchant.reports.view", "merchant.reports.manage",
             "merchant.settlements.view", "merchant.settlements.manage", "merchant.payouts.request", "merchant.settlement_account.manage",
             "merchant.transactions.view", "merchant.transactions.manage",
             "merchant.refunds.view", "merchant.refunds.manage", "merchant.refunds.request",
             "merchant.customers.view", "merchant.customers.manage",             "merchant.paymentlinks.view", "merchant.paymentlinks.manage",
             "dashboard.view", "payments.view", "settlement.view"]),

        ("merchant", "merchant_developer", "Merchant Developer", "Dashboard, API keys, webhooks, sandbox", true,
            ["merchant.apilogs.view",
             "merchant.sandbox.view", "merchant.sandbox.manage", "merchant.sandbox.use",
             "merchant.apikeys.view", "merchant.apikeys.manage",
             "merchant.webhooks.view", "merchant.webhooks.manage",
             "integration.view"]),

        ("merchant", "merchant_support", "Merchant Support", "Read-only: dashboard, transactions, refunds, customers, developer logs & sandbox", true,
            ["merchant.dashboard.view",
             "merchant.transactions.view",
             "merchant.refunds.view",
             "merchant.customers.view",
             "merchant.reports.view",
             "merchant.settlements.view",
             "merchant.paymentlinks.view",
             "merchant.apikeys.view",
             "merchant.webhooks.view",
             "merchant.apilogs.view",
             "merchant.sandbox.view", "merchant.sandbox.use",
             "merchant.users.view",
             "merchant.settings.view",
             "dashboard.view", "payments.view"]),
    ];

    /// <summary>Returns the role name that holds the given permission code, or null.</summary>
    public static string? RoleWithPermission(string permissionCode)
    {
        return DefaultRoles
            .FirstOrDefault(r => r.Permissions.Contains(permissionCode, StringComparer.OrdinalIgnoreCase))
            .Name;
    }

    public static async Task SeedAsync(
        IdentityDbContext db,
        IPasswordHasher hasher,
        IdentitySeedOptions options,
        bool isDevelopment,
        CancellationToken ct = default)
    {
        // --- Permissions (insert any missing codes) ---
        var existingCodes = await db.Permissions.Select(p => p.Code).ToListAsync(ct);
        var codeToId = (await db.Permissions.ToDictionaryAsync(p => p.Code, p => p.Id, ct));
        var anyPermissionAdded = false;

        foreach (var (code, module, description) in DefaultPermissions)
        {
            if (existingCodes.Contains(code, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            var permission = new Permission { Code = code, Module = module, Description = description, IsSystem = true };
            db.Permissions.Add(permission);
            codeToId[code] = permission.Id;
            anyPermissionAdded = true;
        }

        if (anyPermissionAdded)
        {
            await db.SaveChangesAsync(ct);
        }

        // --- Roles (create missing, keep mappings in sync) ---
        var roles = await db.Roles
            .Include(r => r.RolePermissions)
            .ToListAsync(ct);
        var roleByName = roles.ToDictionary(r => r.Name, r => r, StringComparer.OrdinalIgnoreCase);

        foreach (var (scope, code, name, description, isSystem, permissionCodes) in DefaultRoles)
        {
            var role = roleByName.GetValueOrDefault(name);

            if (role is null)
            {
                role = new Role
                {
                    Scope = scope,
                    Code = code,
                    Name = name,
                    Description = description,
                    IsSystem = isSystem
                };
                db.Roles.Add(role);
                await db.SaveChangesAsync(ct);
                roleByName[name] = role;
            }
            else
            {
                if (role.Scope != scope || role.Code != code)
                {
                    role.Scope = scope;
                    role.Code = code;
                }
            }

            var expected = permissionCodes.Select(pc => codeToId[pc]).ToHashSet();
            var current = role.RolePermissions.Select(rp => rp.PermissionId).ToHashSet();

            if (current.SetEquals(expected))
            {
                continue;
            }

            role.RolePermissions.RemoveAll(rp => !expected.Contains(rp.PermissionId));
            foreach (var permissionId in expected.Except(current))
            {
                role.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permissionId });
            }
        }

        await db.SaveChangesAsync(ct);

        // --- Bootstrap admin (only when explicitly enabled) ---
        if (!options.Enabled || string.IsNullOrWhiteSpace(options.BootstrapAdminEmail) || string.IsNullOrWhiteSpace(options.BootstrapAdminPassword))
        {
            return;
        }

// Never seed the well-known dev placeholder as the production Super
        // Admin; the operator supplies the real secret via appsettings or env config.
        if (!isDevelopment &&
            string.Equals(options.BootstrapAdminPassword, IdentitySeedOptions.DevBootstrapPasswordPlaceholder, StringComparison.Ordinal))
        {
            return;
        }

var adminEmail = options.BootstrapAdminEmail.Trim().ToLowerInvariant();
        var adminPhone = PhoneRules.RequireValid(options.BootstrapAdminPhone);
        if (await db.Users.AnyAsync(u => u.Phone == adminPhone || u.Email == adminEmail, ct))
        {
            return;
        }

        var superAdmin = roleByName.GetValueOrDefault(UserAccessResolver.SuperAdminRoleName);
        if (superAdmin is null)
        {
            return;
        }

        db.Users.Add(new User
        {
            Phone = adminPhone,
            Email = adminEmail,
            FullName = "AllTech Administrator",
            Type = UserType.Staff,
            Status = UserStatus.Active,
            PasswordHash = hasher.Hash(options.BootstrapAdminPassword),
            MustChangePassword = !isDevelopment,
            LastLoginAtUtc = null,
            UserRoles = [new UserRole { RoleId = superAdmin.Id }]
        });

        await db.SaveChangesAsync(ct);

        // Leave a clear trail that the bootstrap account exists on first boot.
        db.AuditLogs.Add(new AuditLogEntry
        {
            Action = "identity.bootstrap_admin_created",
            ActorType = "system",
            ResourceType = nameof(User),
            NewValues = $"Bootstrap Super Admin '{adminEmail}' created."
        });

        await db.SaveChangesAsync(ct);
    }
}