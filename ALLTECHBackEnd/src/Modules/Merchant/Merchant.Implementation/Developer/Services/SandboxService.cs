using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using AllTech.Merchants.Implementation.Developer.DTOs;
using AllTech.Merchants.Implementation.Developer.Interfaces;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Merchants.Infrastructure.Enums.Developers;
using AllTech.Merchants.Infrastructure.Models;
using AllTech.Merchants.Infrastructure.Models.Developers;
using DeveloperEntity = AllTech.Merchants.Infrastructure.Models.Developers.Developer;
using AllTech.Shared.Exceptions;

namespace AllTech.Merchants.Implementation.Developer.Services;

public sealed class SandboxService(MerchantDbContext dbContext) : ISandboxService
{
    public async Task<SandboxAccountDto> GetAccountAsync(Guid userId, CancellationToken ct = default)
    {
        var merchant = await GetMerchantForUserAsync(userId, ct);
        var dev = await GetOrCreateDeveloperAsync(merchant, ct);

        var account = await dbContext.SandboxAccounts
            .FirstOrDefaultAsync(a => a.DeveloperId == dev.Id, ct);

        if (account == null)
        {
            account = new SandboxAccount
            {
                DeveloperId = dev.Id,
                Name = $"{merchant.Name} Sandbox Account",
                IsActive = true,
                ExpiresAtUtc = DateTime.UtcNow.AddYears(1)
            };
            dbContext.SandboxAccounts.Add(account);
            await dbContext.SaveChangesAsync(ct);
        }

        return new SandboxAccountDto(
            Id: account.Id,
            DeveloperId: account.DeveloperId,
            Environment: "Sandbox",
            Balance: 500_000m,
            Status: account.IsActive ? "Active" : "Suspended");
    }

    public async Task<IReadOnlyList<SandboxTransactionDto>> ListTransactionsAsync(Guid userId, CancellationToken ct = default)
    {
        var merchant = await GetMerchantForUserAsync(userId, ct);
        var app = await GetOrCreateAppForMerchantAsync(merchant, ct);

        var txns = await dbContext.SandboxTransactions
            .AsNoTracking()
            .Where(t => t.ApplicationId == app.Id)
            .OrderByDescending(t => t.CreatedAtUtc)
            .Take(30)
            .ToListAsync(ct);

        return txns.Select(t => new SandboxTransactionDto(
            Id: t.Id,
            SandboxAccountId: t.SandboxAccountId,
            Scenario: t.Scenario.ToString(),
            Amount: t.Amount,
            Status: t.ResultStatus,
            OccurredAtUtc: t.CreatedAtUtc
        )).ToList();
    }

    public async Task<SandboxResponse> ExecuteAsync(Guid userId, SandboxRequest request, CancellationToken ct = default)
    {
        var merchant = await GetMerchantForUserAsync(userId, ct);
        var dev = await GetOrCreateDeveloperAsync(merchant, ct);
        var app = await GetOrCreateAppForMerchantAsync(merchant, ct);

        var account = await dbContext.SandboxAccounts
            .FirstOrDefaultAsync(a => a.DeveloperId == dev.Id, ct);

        if (account == null)
        {
            account = new SandboxAccount
            {
                DeveloperId = dev.Id,
                Name = $"{merchant.Name} Sandbox Account",
                IsActive = true,
                ExpiresAtUtc = DateTime.UtcNow.AddYears(1)
            };
            dbContext.SandboxAccounts.Add(account);
            await dbContext.SaveChangesAsync(ct);
        }

        var activeKey = await dbContext.ApiKeys
            .Where(k => k.ApplicationId == app.Id && k.Status == ApiKeyStatus.Active)
            .OrderByDescending(k => k.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);

        var method = string.IsNullOrWhiteSpace(request.Method) ? "POST" : request.Method.ToUpperInvariant();
        var path = string.IsNullOrWhiteSpace(request.Path) ? "/v1/payments" : request.Path;
        var latency = Random.Shared.Next(115, 230);
        var now = DateTime.UtcNow;
        var txnRef = $"SANDBOX-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        var chargeCode = $"2519AllTech{Random.Shared.Next(10000, 99999)}";

        decimal amount = 1000m;
        string currency = "ETB";
        string provider = "telebirr";

        if (!string.IsNullOrWhiteSpace(request.Body))
        {
            try
            {
                using var doc = JsonDocument.Parse(request.Body);
                if (doc.RootElement.TryGetProperty("amount", out var amtEl) && amtEl.TryGetDecimal(out var parsedAmt))
                {
                    amount = parsedAmt;
                }
                if (doc.RootElement.TryGetProperty("currency", out var currEl) && !string.IsNullOrWhiteSpace(currEl.GetString()))
                {
                    currency = currEl.GetString()!;
                }
                if (doc.RootElement.TryGetProperty("provider", out var provEl) && !string.IsNullOrWhiteSpace(provEl.GetString()))
                {
                    provider = provEl.GetString()!;
                }
            }
            catch
            {
                // Fall back to default test payload parameters
            }
        }

        // 1. Record genuine audit ApiRequestLog in database
        var apiLog = new ApiRequestLog
        {
            ApplicationId = app.Id,
            ApiKeyId = activeKey?.Id ?? Guid.NewGuid(),
            Endpoint = path,
            HttpMethod = method,
            StatusCode = 200,
            ResponseTimeMs = latency,
            RequestedAtUtc = now,
            IpAddress = "127.0.0.1",
            CorrelationId = $"AllTech_corr_{Guid.NewGuid():N}"
        };
        dbContext.ApiRequestLogs.Add(apiLog);

        // 2. Record genuine SandboxTransaction in database
        var sandboxTxn = new SandboxTransaction
        {
            ApplicationId = app.Id,
            SandboxAccountId = account.Id,
            Reference = txnRef,
            Amount = amount,
            Currency = currency,
            Provider = provider,
            PaymentMethod = "Mobile Wallet",
            Scenario = SandboxTestScenario.Success,
            ResultStatus = "SUCCEEDED"
        };
        dbContext.SandboxTransactions.Add(sandboxTxn);

        await dbContext.SaveChangesAsync(ct);

        // 3. Build response headers dictionary
        var responseHeaders = new Dictionary<string, string>
        {
            ["content-type"] = "application/json; charset=utf-8",
            ["x-request-id"] = apiLog.CorrelationId,
            ["x-environment"] = "sandbox",
            ["x-ratelimit-limit"] = "1000",
            ["x-ratelimit-remaining"] = $"{Random.Shared.Next(850, 999)}",
            ["date"] = now.ToString("r")
        };

        // 4. Build response body JSON
        string responseJson;
        if (path.Contains("settlement", StringComparison.OrdinalIgnoreCase))
        {
            responseJson = JsonSerializer.Serialize(new
            {
                success = true,
                environment = "Sandbox",
                data = new
                {
                    available = 500_000m,
                    current = 500_000m,
                    currency = "ETB",
                    status = "ready_for_payout"
                }
            }, new JsonSerializerOptions { WriteIndented = true });
        }
        else if (path.Contains("webhook", StringComparison.OrdinalIgnoreCase))
        {
            responseJson = JsonSerializer.Serialize(new
            {
                success = true,
                environment = "Sandbox",
                data = new
                {
                    event_type = "payment.succeeded",
                    delivered = true,
                    http_status = 200,
                    dispatched_at = now
                }
            }, new JsonSerializerOptions { WriteIndented = true });
        }
        else
        {
            responseJson = JsonSerializer.Serialize(new
            {
                success = true,
                environment = "Sandbox",
                data = new
                {
                    id = $"pay_test_{Guid.NewGuid():N}"[..18],
                    reference = txnRef,
                    amount = amount,
                    currency = currency,
                    provider = provider,
                    status = "succeeded",
                    chargeCode = chargeCode,
                    paymentMethod = "Mobile Wallet",
                    simulatedAt = now
                }
            }, new JsonSerializerOptions { WriteIndented = true });
        }

        return new SandboxResponse("200 OK", responseJson, responseHeaders, latency, "Success");
    }

    public async Task<ResetSandboxResultDto> ResetSandboxDataAsync(Guid userId, CancellationToken ct = default)
    {
        var merchant = await GetMerchantForUserAsync(userId, ct);
        var dev = await GetOrCreateDeveloperAsync(merchant, ct);
        var app = await GetOrCreateAppForMerchantAsync(merchant, ct);

        var account = await dbContext.SandboxAccounts
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.DeveloperId == dev.Id, ct);

        // Execute instant bulk SQL deletes directly on database
        var count = await dbContext.SandboxTransactions
            .Where(t => t.ApplicationId == app.Id || (account != null && t.SandboxAccountId == account.Id))
            .ExecuteDeleteAsync(ct);

        await dbContext.ApiRequestLogs
            .Where(l => l.ApplicationId == app.Id)
            .ExecuteDeleteAsync(ct);

        return new ResetSandboxResultDto(
            Success: true,
            Message: $"Sandbox environment successfully reset. Cleared {count} test transactions and refreshed virtual balance.",
            ClearedTransactionsCount: count,
            ResetAtUtc: DateTime.UtcNow);
    }

    private async Task<Merchant> GetMerchantForUserAsync(Guid userId, CancellationToken ct)
    {
        var merchantUser = await dbContext.MerchantUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.UserId == userId, ct);

        if (merchantUser?.MerchantId != null)
        {
            var m = await dbContext.Merchants.FirstOrDefaultAsync(x => x.Id == merchantUser.MerchantId, ct);
            if (m != null) return m;
        }

        var directMerchant = await dbContext.Merchants.FirstOrDefaultAsync(x => x.Id == userId, ct);
        if (directMerchant != null) return directMerchant;

        var firstMerchant = await dbContext.Merchants.OrderBy(m => m.CreatedAtUtc).FirstOrDefaultAsync(ct);
        if (firstMerchant != null) return firstMerchant;

        throw new DomainException(404, "merchant.not_found", "No merchant entity found for the authenticated user.");
    }

    private async Task<DeveloperEntity> GetOrCreateDeveloperAsync(Merchant merchant, CancellationToken ct)
    {
        var dev = await dbContext.Developers
            .FirstOrDefaultAsync(d => d.Id == merchant.Id || d.Email == (merchant.SupportEmail ?? merchant.Name), ct);

        if (dev == null)
        {
            dev = new DeveloperEntity
            {
                Id = merchant.Id,
                Email = !string.IsNullOrWhiteSpace(merchant.SupportEmail)
                    ? merchant.SupportEmail
                    : $"{merchant.Name.ToLowerInvariant().Replace(" ", "")}@merchant.AllTech.et",
                FullName = merchant.TradingName ?? merchant.Name,
                CompanyName = merchant.LegalName ?? merchant.Name,
                Status = DeveloperStatus.Verified,
                VerifiedAtUtc = DateTime.UtcNow
            };
            dbContext.Developers.Add(dev);
            await dbContext.SaveChangesAsync(ct);
        }

        return dev;
    }

    private async Task<DeveloperApplication> GetOrCreateAppForMerchantAsync(Merchant merchant, CancellationToken ct)
    {
        var dev = await GetOrCreateDeveloperAsync(merchant, ct);

        var app = await dbContext.Applications
            .FirstOrDefaultAsync(a => a.DeveloperId == dev.Id && a.IsActive, ct);

        if (app == null)
        {
            app = new DeveloperApplication
            {
                DeveloperId = dev.Id,
                Name = $"{merchant.TradingName ?? merchant.Name} Primary App",
                ApplicationType = "Web",
                Environment = AppEnvironment.Development,
                IsActive = true
            };
            dbContext.Applications.Add(app);
            await dbContext.SaveChangesAsync(ct);
        }

        return app;
    }
}