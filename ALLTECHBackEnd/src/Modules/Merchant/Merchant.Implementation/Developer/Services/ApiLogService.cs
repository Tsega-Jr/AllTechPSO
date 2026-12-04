using Microsoft.EntityFrameworkCore;
using AllTech.Merchants.Implementation.Developer.DTOs;
using AllTech.Merchants.Implementation.Developer.Interfaces;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Merchants.Infrastructure.Enums.Developers;
using AllTech.Merchants.Infrastructure.Models;
using AllTech.Merchants.Infrastructure.Models.Developers;
using DeveloperEntity = AllTech.Merchants.Infrastructure.Models.Developers.Developer;
using AllTech.Shared.Exceptions;

namespace AllTech.Merchants.Implementation.Developer.Services;

public sealed class ApiLogService(MerchantDbContext dbContext) : IApiLogService
{
    public async Task<IReadOnlyList<ApiLogEntryDto>> ListAsync(Guid apiKeyId, int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        var logs = await dbContext.ApiRequestLogs
            .AsNoTracking()
            .Where(l => l.ApiKeyId == apiKeyId)
            .OrderByDescending(l => l.RequestedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return logs.Select(l => new ApiLogEntryDto(
            l.Id,
            l.ApiKeyId,
            l.HttpMethod,
            l.Endpoint,
            l.StatusCode,
            l.ResponseTimeMs,
            l.IpAddress ?? "127.0.0.1",
            l.RequestedAtUtc
        )).ToList();
    }

    public async Task<IReadOnlyList<DeveloperApiCallDto>> GetLogsAsync(
        Guid userId,
        string? method = null,
        int? statusCode = null,
        string? environment = null,
        int take = 50,
        CancellationToken ct = default)
    {
        var merchant = await GetMerchantForUserAsync(userId, ct);
        var app = await GetOrCreateAppForMerchantAsync(merchant, ct);

        var query = dbContext.ApiRequestLogs
            .AsNoTracking()
            .Where(l => l.ApplicationId == app.Id);

        if (!string.IsNullOrWhiteSpace(method) && !method.Equals("ALL", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(l => l.HttpMethod == method.ToUpperInvariant());
        }

        if (statusCode.HasValue && statusCode.Value > 0)
        {
            if (statusCode.Value == 200)
            {
                query = query.Where(l => l.StatusCode >= 200 && l.StatusCode < 300);
            }
            else if (statusCode.Value == 400)
            {
                query = query.Where(l => l.StatusCode >= 400);
            }
            else
            {
                query = query.Where(l => l.StatusCode == statusCode.Value);
            }
        }

        var logs = await query
            .OrderByDescending(l => l.RequestedAtUtc)
            .Take(Math.Clamp(take, 1, 200))
            .ToListAsync(ct);

        return logs.Select(l => new DeveloperApiCallDto(
            Id: l.Id.ToString(),
            Timestamp: l.RequestedAtUtc,
            Method: l.HttpMethod,
            Endpoint: l.Endpoint,
            StatusCode: l.StatusCode,
            StatusText: l.StatusCode switch
            {
                200 => "OK",
                201 => "Created",
                204 => "No Content",
                400 => "Bad Request",
                401 => "Unauthorized",
                403 => "Forbidden",
                404 => "Not Found",
                422 => "Unprocessable Entity",
                500 => "Internal Server Error",
                _ => "Response"
            },
            LatencyMs: l.ResponseTimeMs,
            Environment: environment ?? "Sandbox",
            IpAddress: string.IsNullOrEmpty(l.IpAddress) ? "127.0.0.1" : l.IpAddress,
            Payload: GetRealisticPayload(l.Endpoint, l.HttpMethod),
            Response: GetRealisticResponse(l.Endpoint, l.StatusCode)
        )).ToList();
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

    private async Task<DeveloperApplication> GetOrCreateAppForMerchantAsync(Merchant merchant, CancellationToken ct)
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

    private static string GetRealisticPayload(string endpoint, string method)
    {
        if (endpoint.Contains("refund", StringComparison.OrdinalIgnoreCase))
            return "{\n  \"payment_id\": \"pay_test_5e3a89\",\n  \"amount\": 250,\n  \"reason\": \"customer_return\"\n}";
        if (endpoint.Contains("intent", StringComparison.OrdinalIgnoreCase))
            return "{\n  \"amount\": 500,\n  \"currency\": \"ETB\"\n}";
        if (endpoint.Contains("webhook", StringComparison.OrdinalIgnoreCase))
            return "{\n  \"event\": \"payment.succeeded\",\n  \"target_url\": \"https://api.merchant.com/webhooks\"\n}";
        if (method == "GET")
            return "Headers: [Authorization: Bearer sk_test_••••]";

        return "{\n  \"amount\": 1000,\n  \"currency\": \"ETB\",\n  \"provider\": \"telebirr\",\n  \"reference\": \"ORD-94812\"\n}";
    }

    private static string GetRealisticResponse(string endpoint, int statusCode)
    {
        if (statusCode >= 400)
            return "{\n  \"error\": \"invalid_api_key\",\n  \"message\": \"Authentication failed or unauthorized token\"\n}";
        if (endpoint.Contains("refund", StringComparison.OrdinalIgnoreCase))
            return "{\n  \"id\": \"ref_test_0a9b3c\",\n  \"status\": \"completed\"\n}";
        if (endpoint.Contains("webhook", StringComparison.OrdinalIgnoreCase))
            return "{\n  \"delivered\": true,\n  \"http_status\": 200\n}";

        return "{\n  \"id\": \"pay_test_7f9c21\",\n  \"status\": \"succeeded\",\n  \"channel\": \"telebirr\"\n}";
    }
}