using Microsoft.EntityFrameworkCore;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models;
using AllTech.Admin.Infrastructure.Models.Fees;

namespace AllTech.Admin.Infrastructure;

public static class AdminSeeder
{
    public static async Task SeedAsync(AdminDbContext db, CancellationToken ct = default)
    {
        await SeedSystemSettingsAsync(db, ct);
        await SeedFeatureFlagsAsync(db, ct);
        await SeedConfigurationVersionsAsync(db, ct);
        await SeedOperationalAlertsAsync(db, ct);
        //await SeedDocumentTypesAsync(db, ct);
        await SeedMerchantSettingsAsync(db, ct);
        await SeedApprovalPoliciesAsync(db, ct);
        await SeedFeePlansAsync(db, ct);
        await db.SaveChangesAsync(ct);
    }

    private static async Task SeedSystemSettingsAsync(AdminDbContext db, CancellationToken ct)
    {
        var existing = await db.SystemSettings.Select(s => s.Key).ToHashSetAsync(ct);
        var settings = new[]
        {
            new SystemSetting { Key = "platform.name",                      Value = "\"AllTech\"",                         Description = "Public platform display name",                       Module = "General",       IsSensitive = false },
            new SystemSetting { Key = "platform.support_email",             Value = "\"support@alltech.et\"",              Description = "Support contact email shown to merchants",           Module = "General",       IsSensitive = false },
            new SystemSetting { Key = "platform.default_currency",          Value = "\"ETB\"",                          Description = "Default settlement currency (ISO 4217)",             Module = "General",       IsSensitive = false },
            new SystemSetting { Key = "platform.default_country",           Value = "\"ET\"",                           Description = "Default country code (ISO 3166-1 alpha-2)",          Module = "General",       IsSensitive = false },
            new SystemSetting { Key = "platform.timezone",                  Value = "\"Africa/Addis_Ababa\"",           Description = "Platform timezone for reports and scheduling",       Module = "General",       IsSensitive = false },
            new SystemSetting { Key = "security.max_login_attempts",        Value = "5",                                Description = "Failed login attempts before account lockout",       Module = "Security",      IsSensitive = false },
            new SystemSetting { Key = "security.lockout_minutes",           Value = "15",                               Description = "Account lockout duration in minutes",                Module = "Security",      IsSensitive = false },
            new SystemSetting { Key = "security.jwt_expiry_minutes",        Value = "60",                               Description = "JWT access token lifetime in minutes",               Module = "Security",      IsSensitive = false },
            new SystemSetting { Key = "security.reset_token_ttl_minutes",   Value = "30",                               Description = "Password reset token TTL in minutes",                Module = "Security",      IsSensitive = false },
            new SystemSetting { Key = "security.require_mfa_for_staff",     Value = "false",                            Description = "Enforce MFA for all staff accounts",                 Module = "Security",      IsSensitive = false },
            new SystemSetting { Key = "payment.intent_expiry_minutes",      Value = "30",                               Description = "Payment intent expiry window in minutes",            Module = "Payment",       IsSensitive = false },
            new SystemSetting { Key = "payment.max_retry_attempts",         Value = "3",                                Description = "Maximum provider retry attempts per intent",         Module = "Payment",       IsSensitive = false },
            new SystemSetting { Key = "payment.min_amount_etb",             Value = "100",                              Description = "Minimum transaction amount in ETB cents",            Module = "Payment",       IsSensitive = false },
            new SystemSetting { Key = "payment.max_amount_etb",             Value = "500000000",                        Description = "Maximum single transaction amount in ETB cents",     Module = "Payment",       IsSensitive = false },
            new SystemSetting { Key = "payment.default_provider",           Value = "\"telebirr\"",                     Description = "Default payment provider code",                      Module = "Payment",       IsSensitive = false },
            new SystemSetting { Key = "fees.default_percentage_bps",        Value = "150",                              Description = "Default fee in basis points (1.5%)",                 Module = "Fees",          IsSensitive = false },
            new SystemSetting { Key = "fees.vat_rate_pct",                  Value = "15",                               Description = "VAT rate applied to AllTech fees (%)",                  Module = "Fees",          IsSensitive = false },
            new SystemSetting { Key = "fees.minimum_fee_etb",               Value = "500",                              Description = "Minimum fee per transaction in ETB cents",           Module = "Fees",          IsSensitive = false },
            new SystemSetting { Key = "notifications.webhook_timeout_seconds", Value = "10",                            Description = "Outbound webhook HTTP timeout in seconds",           Module = "Notifications", IsSensitive = false },
            new SystemSetting { Key = "notifications.webhook_max_retries",  Value = "5",                                Description = "Maximum webhook delivery retry attempts",            Module = "Notifications", IsSensitive = false },
            new SystemSetting { Key = "notifications.smtp_from_address",    Value = "\"noreply@alltech.et\"",              Description = "SMTP sender address for system emails",              Module = "Notifications", IsSensitive = false },
            new SystemSetting { Key = "risk.velocity_window_seconds",       Value = "3600",                             Description = "Velocity check rolling window in seconds",           Module = "Risk",          IsSensitive = false },
            new SystemSetting { Key = "risk.max_transactions_per_window",   Value = "100",                              Description = "Max transactions per merchant per velocity window",  Module = "Risk",          IsSensitive = false },
            new SystemSetting { Key = "risk.sanctions_screening_enabled",   Value = "true",                             Description = "Enable automatic sanctions screening on onboarding", Module = "Risk",          IsSensitive = false },
            new SystemSetting { Key = "maintenance.mode_enabled",           Value = "false",                            Description = "Put the platform into maintenance mode",             Module = "Maintenance",   IsSensitive = false },
            new SystemSetting { Key = "maintenance.message",                Value = "\"Scheduled maintenance in progress. Back shortly.\"", Description = "Message shown during maintenance", Module = "Maintenance", IsSensitive = false },
        };
        foreach (var s in settings.Where(s => !existing.Contains(s.Key)))
        {
            s.UpdatedAtUtc = DateTime.UtcNow;
            db.SystemSettings.Add(s);
        }
    }

    private static async Task SeedFeatureFlagsAsync(AdminDbContext db, CancellationToken ct)
    {
        var existing = await db.FeatureFlags.Select(f => f.Code).ToHashSetAsync(ct);
        var flags = new[]
        {
            new FeatureFlag { Code = "telebirr_payments",        Name = "Telebirr Payments",         Description = "Enable Telebirr as a payment provider",                     DefaultEnabled = true  },
            new FeatureFlag { Code = "mpesa_payments",           Name = "M-PESA Payments",           Description = "Enable M-PESA as a payment provider",                       DefaultEnabled = false },
            new FeatureFlag { Code = "cbe_birr_payments",        Name = "CBE Birr Payments",         Description = "Enable CBE Birr as a payment provider",                     DefaultEnabled = false },
            new FeatureFlag { Code = "card_payments",            Name = "Card Payments",             Description = "Enable card (Visa/Mastercard) payment processing",           DefaultEnabled = false },
            new FeatureFlag { Code = "merchant_self_onboarding", Name = "Merchant Self-Onboarding", Description = "Allow merchants to register without staff intervention",      DefaultEnabled = true  },
            new FeatureFlag { Code = "kyb_auto_approval",        Name = "KYB Auto-Approval",        Description = "Automatically approve low-risk KYB submissions",             DefaultEnabled = false },
            new FeatureFlag { Code = "sandbox_mode",             Name = "Sandbox Mode",             Description = "Enable sandbox/test environment for merchants",              DefaultEnabled = true  },
            new FeatureFlag { Code = "webhook_retries",          Name = "Webhook Retries",          Description = "Enable automatic retry on failed webhook deliveries",        DefaultEnabled = true  },
            new FeatureFlag { Code = "payment_routing_v2",       Name = "Payment Routing v2",       Description = "Use the new weighted routing engine (Phase 2)",              DefaultEnabled = false },
            new FeatureFlag { Code = "ledger_double_entry",      Name = "Double-Entry Ledger",      Description = "Enable double-entry ledger for all transactions",            DefaultEnabled = false },
            new FeatureFlag { Code = "sanctions_screening",      Name = "Sanctions Screening",      Description = "Run AML/sanctions checks on merchant onboarding",           DefaultEnabled = true  },
            new FeatureFlag { Code = "pep_rescreening",          Name = "PEP Re-Screening",         Description = "Periodic re-screening of beneficial owners for PEP status",  DefaultEnabled = false },
            new FeatureFlag { Code = "fee_invoicing",            Name = "Fee Invoicing",            Description = "Generate statutory VAT invoices for merchant fees",         DefaultEnabled = false },
            new FeatureFlag { Code = "qr_code_payments",         Name = "QR Code Payments",        Description = "Enable QR code generation for payment links",               DefaultEnabled = true  },
            new FeatureFlag { Code = "subscription_billing",     Name = "Subscription Billing",    Description = "Enable recurring subscription payment mandates",            DefaultEnabled = false },
        };
        foreach (var f in flags.Where(f => !existing.Contains(f.Code)))
            db.FeatureFlags.Add(f);
    }

    private static async Task SeedConfigurationVersionsAsync(AdminDbContext db, CancellationToken ct)
    {
        var existingKeys = await db.ConfigurationVersions.Select(c => c.ConfigKey).ToHashSetAsync(ct);
        var configs = new[]
        {
            ("routing.default_strategy",      "{\"strategy\":\"priority\",\"fallback\":\"least_cost\",\"timeout_ms\":5000}"),
            ("telebirr.api_config",           "{\"base_url\":\"https://api.ethiotelecom.et/payment\",\"timeout_seconds\":30,\"version\":\"v1\"}"),
            ("settlement.schedule",           "{\"frequency\":\"daily\",\"cutoff_hour\":22,\"cutoff_timezone\":\"Africa/Addis_Ababa\",\"min_amount_etb\":10000}"),
            ("kyb.required_documents",        "{\"sole_proprietorship\":[\"trade_license\",\"tin_certificate\",\"id_document\"],\"plc\":[\"memorandum\",\"articles\",\"trade_license\",\"tin_certificate\",\"board_resolution\"]}"),
            ("risk.velocity_thresholds",      "{\"standard\":{\"max_txn_per_hour\":50,\"max_amount_per_hour_etb\":500000},\"elevated\":{\"max_txn_per_hour\":20,\"max_amount_per_hour_etb\":200000}}"),
            ("notifications.email_templates", "{\"welcome\":\"welcome_merchant_v1\",\"kyb_approved\":\"kyb_approved_v1\",\"payment_received\":\"payment_received_v1\"}"),
        };
        foreach (var (key, value) in configs.Where(c => !existingKeys.Contains(c.Item1)))
        {
            db.ConfigurationVersions.Add(new ConfigurationVersion
            {
                ConfigKey = key, Version = 1, Value = value, Status = "active",
                ApprovedAtUtc = DateTime.UtcNow, EffectiveFromUtc = DateTime.UtcNow
            });
        }
    }

    private static async Task SeedOperationalAlertsAsync(AdminDbContext db, CancellationToken ct)
    {
        if (await db.OperationalAlerts.AnyAsync(ct)) return;
        var alerts = new[]
        {
            new OperationalAlert { AlertType = "provider_degraded",     Severity = "warning",  Source = "health_monitor",  Message = "Telebirr API response time exceeded 3s threshold (avg 3.8s over last 15 min)", Status = "open"         },
            new OperationalAlert { AlertType = "kyb_queue_backlog",     Severity = "info",     Source = "onboarding",      Message = "12 merchant KYB applications pending review for more than 48 hours",           Status = "open"         },
            new OperationalAlert { AlertType = "settlement_delayed",    Severity = "warning",  Source = "settlement",      Message = "Daily settlement batch for 2026-10-10 completed 47 minutes past cutoff",       Status = "acknowledged" },
            new OperationalAlert { AlertType = "high_failure_rate",     Severity = "critical", Source = "payment_engine",  Message = "Payment failure rate spiked to 18% in the last 30 minutes (threshold: 5%)",    Status = "open"         },
            new OperationalAlert { AlertType = "webhook_failures",      Severity = "warning",  Source = "webhook_service", Message = "Merchant AllTech-demo-001 webhook endpoint returning 503 - 23 deliveries queued", Status = "open"         },
            new OperationalAlert { AlertType = "disk_usage_high",       Severity = "info",     Source = "infrastructure",  Message = "PostgreSQL data volume at 72% capacity - consider archiving old audit logs",    Status = "resolved",    ResolvedAtUtc = DateTime.UtcNow.AddHours(-2) },
            new OperationalAlert { AlertType = "sanctions_match",       Severity = "critical", Source = "compliance",      Message = "Possible sanctions match detected for beneficial owner during KYB screening",   Status = "open"         },
            new OperationalAlert { AlertType = "api_rate_limit_breach", Severity = "info",     Source = "rate_limiter",    Message = "IP 196.188.45.12 hit the global rate limit 3 times in the last hour",           Status = "resolved",    ResolvedAtUtc = DateTime.UtcNow.AddHours(-5) },
        };
        foreach (var a in alerts) db.OperationalAlerts.Add(a);
    }
/*
    private static async Task SeedDocumentTypesAsync(AdminDbContext db, CancellationToken ct)
    {
        if (await db.DocumentTypes.AnyAsync(ct))
            return;

        const long tenMb = 10L * 1024 * 1024;
        var pdf = new[] { "pdf" };
        var pdfMime = new[] { "application/pdf" };
        var idExt = new[] { "pdf", "jpg", "jpeg", "png" };
        var idMime = new[] { "application/pdf", "image/jpeg", "image/png" };
        var now = DateTime.UtcNow;

        var types = new[]
        {
            new DocumentType { Name = "Trade License",             Module = "merchant", DocumentCategory = DocumentCategory.KybVerification, AllowedExtensions = [..pdf],   AllowedMimeTypes = [..pdfMime], MaxFileSizeBytes = tenMb, Description = "Valid Ethiopian trade license", UpdatedAtUtc = now },
            new DocumentType { Name = "TIN Certificate",           Module = "merchant", DocumentCategory = DocumentCategory.KybVerification, AllowedExtensions = [..pdf],   AllowedMimeTypes = [..pdfMime], MaxFileSizeBytes = tenMb, Description = "Tax identification certificate", UpdatedAtUtc = now },
            new DocumentType { Name = "ID Document",               Module = "shared",   DocumentCategory = DocumentCategory.KybVerification, AllowedExtensions = [..idExt], AllowedMimeTypes = [..idMime],  MaxFileSizeBytes = tenMb, Description = "National ID or equivalent identity document", UpdatedAtUtc = now },
            new DocumentType { Name = "Memorandum of Association", Module = "merchant", DocumentCategory = DocumentCategory.KybVerification, AllowedExtensions = [..pdf],   AllowedMimeTypes = [..pdfMime], MaxFileSizeBytes = tenMb, Description = "Memorandum of association for PLCs", UpdatedAtUtc = now },
            new DocumentType { Name = "Articles of Association",   Module = "merchant", DocumentCategory = DocumentCategory.KybVerification, AllowedExtensions = [..pdf],   AllowedMimeTypes = [..pdfMime], MaxFileSizeBytes = tenMb, Description = "Articles of association for PLCs", UpdatedAtUtc = now },
            new DocumentType { Name = "Board Resolution",          Module = "merchant", DocumentCategory = DocumentCategory.KybVerification, AllowedExtensions = [..pdf],   AllowedMimeTypes = [..pdfMime], MaxFileSizeBytes = tenMb, Description = "Board resolution authorizing the application", UpdatedAtUtc = now },
        };

        db.DocumentTypes.AddRange(types);
    }*/

    /// <summary>Frozen with Merchant Configuration — never re-seed its permissions or thresholds.</summary>
    private const string FrozenLimitIncreaseAction = "merchant.settings.increase_limit";

    private static async Task SeedApprovalPoliciesAsync(AdminDbContext db, CancellationToken ct)
    {
        // Permission codes below exist in Identity's catalog (IdentitySeeder) so the
        // policies can actually be enforced.
        var policies = new[]
        {
            P("merchant.application.approve",       "Merchant application approval", "merchant", "merchants.view",       "merchants.approve",     1, null,     72, false, "Approves a KYB-reviewed merchant application. Merchant.Api activates the merchant."),
            P("merchant.activate",                  "Merchant activation",           "merchant", "merchants.view",       "merchants.approve",     1, null,     72, false, "Activates a merchant in Merchant.Api."),
            P("merchant.reinstate",                 "Merchant reinstatement",        "merchant", "merchants.edit",       "merchants.approve",     1, null,     72, false, "Reinstates a suspended merchant."),
            P("merchant.suspend",                   "Merchant suspension",           "merchant", "merchants.edit",       "merchants.approve",     1, null,     72, false, "Suspends a merchant in Merchant.Api."),
            P(FrozenLimitIncreaseAction,            "Merchant limit increase",       "admin",    "merchant.settings.propose", "merchant.settings.approve", 1, 50000000, 72, false, "Raises a merchant's transaction limits. Applied in Admin."),
            P("merchant.settlement_account.change", "Settlement account change",     "merchant", "merchants.edit",       "settlement.manage",     2, null,     24, true,  "Changes the bank account a merchant is paid into."),
            P("provider.config.live_change",        "Provider live configuration",   "payment",  "providers.configure",  "providers.configure",   2, null,     72, true,  "Changes a provider's live configuration."),
            P("provider.availability.change",       "Provider availability",         "payment",  "providers.configure",  "providers.configure",   1, null,     24, false, "Turns a provider on or off for routing."),
            P("routing.rule.publish",               "Routing rule publish",          "payment",  "providers.configure",  "providers.configure",   2, null,     72, true,  "Publishes a payment routing rule."),
            P("fee.plan.activate",                  "Fee plan version activation",   "admin",    "configuration.edit",   "configuration.approve", 1, null,     72, false, "Activates a fee plan version in Admin's fee catalog."),
            P("fee.plan.suspend",                   "Fee plan suspension",           "admin",    "configuration.edit",   "configuration.approve", 1, null,     72, false, "Suspends a fee plan in Admin's fee catalog."),
            P("fee.plan.reinstate",                 "Fee plan reinstatement",        "admin",    "configuration.edit",   "configuration.approve", 1, null,     72, false, "Returns a suspended fee plan to active."),
            P("fee.override.create",               "Merchant fee override",         "admin",    "configuration.edit",   "configuration.approve", 1, null,     72, false, "Activates a negotiated fee exception for one merchant."),
            P("provider_fee.schedule.activate",     "Provider cost schedule",        "admin",    "configuration.edit",   "configuration.approve", 1, null,     72, false, "Activates a provider cost schedule."),
            P("approval.policy.change",             "Approval policy change",        "admin",    "configuration.edit",   "configuration.approve", 1, null,     72, false, "Changes who may propose or approve an action."),
            P("refund.approve",                     "Refund approval",               "payment",  "payments.refund",      "payments.manage",       1, 10000000, 24, false, "Authorizes Payment to execute a refund."),
            P("settlement.approve",                 "Settlement approval",           "payment",  "settlement.manage",    "settlement.manage",     2, null,     24, true,  "Authorizes a settlement batch."),
            P("ledger.adjustment.post",             "Ledger adjustment",             "payment",  "payments.manage",      "settlement.manage",     1, 5000000,  24, true,  "Posts a manual ledger adjustment."),
            P("payout.hold",                        "Payout hold",                   "payment",  "settlement.manage",    "settlement.manage",     1, null,     24, false, "Places a payout on compliance hold in Payment."),
            P("payout.release",                     "Payout release",                "payment",  "settlement.manage",    "settlement.manage",     1, null,     24, false, "Releases a payout from compliance hold."),
            P("payout.retry",                       "Payout retry",                  "payment",  "settlement.manage",    "settlement.manage",     1, null,     24, true,  "Re-queues a failed or pending payout for disbursement."),
            P("payout.status_inquiry",              "Payout status check",           "payment",  "settlement.manage",    "settlement.manage",     1, null,     24, false, "Asks Payment to re-check a payout's outcome with the provider."),
            P("settlement.recalculate",             "Settlement recalculation",      "payment",  "settlement.manage",    "settlement.manage",     1, null,     24, false, "Recomputes a settlement batch's totals from the ledger. Posts nothing."),
            P("reconciliation.run",                 "Reconciliation run",            "payment",  "settlement.manage",    "settlement.manage",     1, null,     24, false, "Runs matching on the latest pending provider statement."),
            P("financial_exception.resolve",        "Exception resolution",          "payment",  "settlement.manage",    "settlement.manage",     1, null,     72, false, "Marks a reconciliation exception resolved in Payment. Moves no money."),
            // Risk rules live in Payment; an approved change is delivered to Payment's /internal/v1/risk/rules.
            P("risk.rule.create",                   "Risk rule creation",            "payment",  "payments.manage",      "payments.manage",       1, null,     72, false, "Adds a fraud/risk rule in Payment."),
            P("risk.rule.update",                   "Risk rule change",              "payment",  "payments.manage",      "payments.manage",       1, null,     72, false, "Changes an existing Payment risk rule."),
            P("risk.rule.status_change",            "Risk rule enable/disable",      "payment",  "payments.manage",      "payments.manage",       1, null,     72, false, "Turns a Payment risk rule on or off."),
            P("flag.change_prod",                  "Production feature flag",       "admin",    "feature_flags.edit",   "configuration.approve", 1, null,     72, false, "Changes a feature flag in production."),
        };

        var existing = await db.ApprovalPolicies.ToDictionaryAsync(p => p.ActionType, ct);
        foreach (var seed in policies)
        {
            if (!existing.TryGetValue(seed.ActionType, out var row))
            {
                db.ApprovalPolicies.Add(seed);
                continue;
            }

            // Descriptive metadata is always safe to fill in.
            row.DisplayName  ??= seed.DisplayName;
            row.TargetModule ??= seed.TargetModule;
            row.Description  ??= seed.Description;

            // Maker-checker minimum, applied to every row (staff-edited ones too): never 0 approvers.
            if (row.RequiredApprovals < 1)
                row.RequiredApprovals = 1;

            // Older seeds described some actions as running without an approver; that is no longer true.
            if (row.Description?.Contains("without a second approver", StringComparison.OrdinalIgnoreCase) == true)
                row.Description = seed.Description;

            // Rows edited through an approval (UpdatedBy set) are owned by staff now.
            if (row.UpdatedBy is not null || seed.ActionType == FrozenLimitIncreaseAction)
                continue;

            row.ProposerPermission   = seed.ProposerPermission;
            row.ApproverPermission   = seed.ApproverPermission;
            row.RequiredApprovals    = seed.RequiredApprovals;
            row.AmountThresholdMinor = seed.AmountThresholdMinor;
            row.ExpiryHours          = seed.ExpiryHours;
            row.ForbiddenSameRole    = seed.ForbiddenSameRole;
        }

        static ApprovalPolicy P(string action, string name, string module, string proposer, string approver,
            int required, long? thresholdMinor, int expiryHours, bool forbidSameRole, string description) => new()
        {
            ActionType           = action,
            DisplayName          = name,
            TargetModule         = module,
            ProposerPermission   = proposer,
            ApproverPermission   = approver,
            RequiredApprovals    = required,
            AmountThresholdMinor = thresholdMinor,
            ExpiryHours          = expiryHours,
            ForbiddenSameRole    = forbidSameRole,
            Description          = description,
            IsActive             = true
        };
    }

    /// <summary>
    /// Seeds the four plans Merchant Configuration currently hard-codes, so Admin's fee
    /// catalog starts aligned with what staff already see.
    /// </summary>
    private static async Task SeedFeePlansAsync(AdminDbContext db, CancellationToken ct)
    {
        var existing = await db.FeePlans.Select(p => p.PlanCode).ToHashSetAsync(ct);
        var now = DateTime.UtcNow;

        var seeds = new (string Code, string Name, string Desc, FeeRule Rule)[]
        {
            ("standard_merchant", "Standard Merchant", "1.5% blended rate with 1 ETB min / 50 ETB cap",
                new FeeRule { Name = "Standard processing", CalculationType = "percentage", PercentageBps = 150, MinFeeMinor = 100, MaxFeeMinor = 5000 }),
            ("high_volume_merchant", "High Volume Merchant", "1.2% blended rate for high-velocity merchants",
                new FeeRule { Name = "High volume processing", CalculationType = "percentage", PercentageBps = 120 }),
            ("flat_rate", "Flat Rate Plan", "Fixed 5.00 ETB per transaction fee",
                new FeeRule { Name = "Flat fee", CalculationType = "fixed", FixedAmountMinor = 500 }),
            ("enterprise_tiered", "Enterprise Tiered Plan", "Volume-tiered fee plan from 1.0% to 1.4%",
                new FeeRule
                {
                    Name = "Enterprise tiers", CalculationType = "tiered", PercentageBps = 100,
                    Tiers = "[{\"upToMinor\":100000000,\"percentageBps\":140},{\"upToMinor\":1000000000,\"percentageBps\":120},{\"upToMinor\":null,\"percentageBps\":100}]"
                }),
        };

        foreach (var (code, name, desc, rule) in seeds.Where(s => !existing.Contains(s.Code)))
        {
            rule.TransactionType = "payment";
            rule.Currency = "ETB";
            rule.FeeBearer = "merchant";
            rule.Priority = 100;
            rule.Status = "active";

            var version = new FeePlanVersion
            {
                VersionNumber    = 1,
                Status           = FeeStatuses.Active,
                EffectiveFromUtc = now,
                ChangeSummary    = "Initial version seeded from the platform defaults.",
                ApprovedAtUtc    = now,
                Rules            = { rule }
            };
            version.Snapshot = System.Text.Json.JsonSerializer.Serialize(new[]
            {
                new { rule.Name, rule.TransactionType, rule.PaymentMethod, rule.Currency, rule.CalculationType,
                      rule.PercentageBps, rule.FixedAmountMinor, rule.MinFeeMinor, rule.MaxFeeMinor, rule.Tiers,
                      rule.FeeBearer, rule.Priority }
            });

            db.FeePlans.Add(new FeePlan
            {
                PlanCode            = code,
                Name                = name,
                Description         = desc,
                SupportedCurrencies = ["ETB"],
                Status              = FeeStatuses.Active,
                Versions            = { version }
            });
        }
    }

    private static async Task SeedMerchantSettingsAsync(AdminDbContext db, CancellationToken ct)
    {
        var existingMerchants = await db.MerchantSettings.Select(s => s.MerchantId).ToHashSetAsync(ct);
        var mNile = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var mCafe = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var mMerkato = Guid.Parse("33333333-3333-3333-3333-333333333333");
        var now = DateTime.UtcNow;

        var defaultSettings = new[]
        {
            new MerchantSettings
            {
                MerchantId = mNile,
                MaxPerTransaction = 500_000.00m,
                DailyLimit = 2_500_000.00m,
                AllowedCurrencies = ["ETB", "USD"],
                EnabledPaymentMethods = ["telebirr", "cbebirr", "card"],
                FeePlanCode = "high_volume_merchant",
                FeePlanName = "High Volume Merchant",
                Version = 1,
                Status = "active",
                EffectiveFromUtc = now.AddMonths(-3),
                CreatedAtUtc = now.AddMonths(-3),
                UpdatedAtUtc = now.AddMonths(-3)
            },
            new MerchantSettings
            {
                MerchantId = mCafe,
                MaxPerTransaction = 100_000.00m,
                DailyLimit = 500_000.00m,
                AllowedCurrencies = ["ETB"],
                EnabledPaymentMethods = ["telebirr", "cbebirr"],
                FeePlanCode = "standard_merchant",
                FeePlanName = "Standard Merchant",
                Version = 1,
                Status = "active",
                EffectiveFromUtc = now.AddMonths(-1),
                CreatedAtUtc = now.AddMonths(-1),
                UpdatedAtUtc = now.AddMonths(-1)
            },
            new MerchantSettings
            {
                MerchantId = mMerkato,
                MaxPerTransaction = 350_000.00m,
                DailyLimit = 1_500_000.00m,
                AllowedCurrencies = ["ETB", "USD"],
                EnabledPaymentMethods = ["telebirr", "cbebirr", "mpesa"],
                FeePlanCode = "standard_merchant",
                FeePlanName = "Standard Merchant",
                Version = 1,
                Status = "active",
                EffectiveFromUtc = now.AddMonths(-2),
                CreatedAtUtc = now.AddMonths(-2),
                UpdatedAtUtc = now.AddMonths(-2)
            }
        };

        foreach (var s in defaultSettings.Where(s => !existingMerchants.Contains(s.MerchantId)))
        {
            db.MerchantSettings.Add(s);
        }
    }
}
