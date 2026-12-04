using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Exceptions;

namespace AllTech.Payments.Implementation.Services;

public class ReconciliationService : IReconciliationService
{
    private readonly PaymentDbContext _dbContext;
    private readonly ILogger<ReconciliationService> _logger;

    public ReconciliationService(PaymentDbContext dbContext, ILogger<ReconciliationService> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task<ReconciliationStatementDto> IngestStatementAsync(
        IngestStatementRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ValidateIngestRequest(request);

        var statement = new ReconciliationStatement
        {
            ProviderCode = request.ProviderCode.ToUpperInvariant(),
            MerchantId = request.MerchantId,
            Currency = request.Currency.ToUpperInvariant(),
            StatementDate = request.StatementDate,
            PeriodStart = request.PeriodStart,
            PeriodEnd = request.PeriodEnd,
            TotalLineItems = request.LineItems?.Count ?? 0,
            TotalAmountClaimed = request.LineItems?.Sum(l => l.ProviderAmount) ?? 0,
            TotalFeesClaimed = request.LineItems?.Sum(l => l.ProviderFee) ?? 0,
            SourceReference = request.SourceReference,
            Status = "pending"
        };

        _dbContext.ReconciliationStatements.Add(statement);
        await _dbContext.SaveChangesAsync(cancellationToken);

        if (request.LineItems != null && request.LineItems.Count > 0)
        {
            foreach (var line in request.LineItems)
            {
                _dbContext.ReconciliationItems.Add(MapToItem(line, statement.Id, statement.ProviderCode, statement.MerchantId, statement.Currency));
            }
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        _logger.LogInformation("Ingested reconciliation statement {StatementId} for {Provider} with {Count} line items",
            statement.Id, statement.ProviderCode, statement.TotalLineItems);

        return await BuildStatementDtoAsync(statement, cancellationToken);
    }

    public async Task<ReconciliationStatementDto> RunMatchingAsync(
        Guid statementId,
        CancellationToken cancellationToken = default)
    {
        var statement = await _dbContext.ReconciliationStatements
            .FirstOrDefaultAsync(s => s.Id == statementId, cancellationToken);

        if (statement == null)
            throw new DomainException(StatusCodes.Status404NotFound, "reconciliation.not_found", "Reconciliation statement not found.");

        var items = await _dbContext.ReconciliationItems
            .Where(i => i.StatementId == statementId)
            .ToListAsync(cancellationToken);

        var providerRefs = items
            .Where(i => !string.IsNullOrWhiteSpace(i.ProviderTransactionId))
            .Select(i => i.ProviderTransactionId!)
            .Distinct()
            .ToList();

        var internalTransactions = await _dbContext.Transactions
            .AsNoTracking()
            .Where(t => t.ProviderReference != null && providerRefs.Contains(t.ProviderReference)
                     && t.Status == "succeeded")
            .ToListAsync(cancellationToken);

        var txByRef = internalTransactions
            .GroupBy(t => t.ProviderReference!)
            .ToDictionary(g => g.Key, g => g.First());

        foreach (var item in items)
        {
            MatchItem(item, txByRef);
        }

        statement.Status = DetermineStatementStatus(items);
        statement.UpdatedAtUtc = DateTime.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Completed matching for statement {StatementId}: {Matched} matched, {Unmatched} unmatched, {Disputed} disputed",
            statementId,
            items.Count(i => i.MatchStatus == "matched"),
            items.Count(i => i.MatchStatus == "unmatched"),
            items.Count(i => i.MatchStatus == "disputed"));

        return await BuildStatementDtoAsync(statement, cancellationToken);
    }

    public async Task<ReconciliationStatementDto> GetStatementAsync(
        Guid statementId,
        CancellationToken cancellationToken = default)
    {
        var statement = await _dbContext.ReconciliationStatements
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == statementId, cancellationToken);

        if (statement == null)
            throw new DomainException(StatusCodes.Status404NotFound, "reconciliation.not_found", "Reconciliation statement not found.");

        return await BuildStatementDtoAsync(statement, cancellationToken);
    }

    public async Task<IReadOnlyList<ReconciliationStatementDto>> GetStatementsAsync(
        Guid? merchantId = null,
        string? providerCode = null,
        string? status = null,
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.ReconciliationStatements.AsNoTracking();

        if (merchantId.HasValue && merchantId.Value != Guid.Empty)
            query = query.Where(s => s.MerchantId == merchantId.Value);

        if (!string.IsNullOrWhiteSpace(providerCode))
            query = query.Where(s => s.ProviderCode == providerCode.ToUpperInvariant());

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(s => s.Status == status.ToLowerInvariant());

        var statements = await query
            .OrderByDescending(s => s.StatementDate)
            .Take(Math.Clamp(limit, 1, 100))
            .ToListAsync(cancellationToken);

        var results = new List<ReconciliationStatementDto>(statements.Count);
        foreach (var s in statements)
            results.Add(await BuildStatementDtoAsync(s, cancellationToken));

        return results;
    }

    public async Task<IReadOnlyList<ReconciliationItemDto>> GetExceptionsAsync(
        Guid statementId,
        string? matchStatus = null,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.ReconciliationItems
            .AsNoTracking()
            .Where(i => i.StatementId == statementId);

        if (!string.IsNullOrWhiteSpace(matchStatus))
            query = query.Where(i => i.MatchStatus == matchStatus.ToLowerInvariant());

        var items = await query
            .OrderByDescending(i => i.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        return items.Select(MapToItemDto).ToList();
    }

    public async Task<ReconciliationItemDto> UpdateExceptionAsync(
        Guid itemId,
        UpdateExceptionRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var item = await _dbContext.ReconciliationItems
            .FirstOrDefaultAsync(i => i.Id == itemId, cancellationToken);

        if (item == null)
            throw new DomainException(StatusCodes.Status404NotFound, "reconciliation_item.not_found", "Reconciliation item not found.");

        item.ExceptionStatus = request.ExceptionStatus;
        item.Notes = request.Notes ?? item.Notes;
        item.UpdatedAtUtc = DateTime.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);
        return MapToItemDto(item);
    }

    public Task<ReconciliationSummaryDto> RunAsync(
        DateTime fromUtc,
        DateTime toUtc,
        string providerCode,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "ReconciliationService.RunAsync provider={Provider} from={From} to={To}",
            providerCode, fromUtc, toUtc);

        var summary = new ReconciliationSummaryDto
        {
            ProviderCode   = providerCode,
            FromUtc        = fromUtc,
            ToUtc          = toUtc,
            TotalMatched   = 0,
            TotalMismatched = 0,
            TotalMissing   = 0,
            TotalExtra     = 0
        };

        return Task.FromResult(summary);
    }

    private static void MatchItem(ReconciliationItem item, Dictionary<string, Transaction> txByRef)
    {
        if (string.IsNullOrWhiteSpace(item.ProviderTransactionId))
        {
            item.MatchStatus = "unmatched";
            item.DiscrepancyReason = "No provider transaction ID provided";
            item.ExceptionStatus = "open";
            return;
        }

        if (!txByRef.TryGetValue(item.ProviderTransactionId, out var tx))
        {
            item.MatchStatus = "unmatched";
            item.DiscrepancyReason = "No matching internal transaction found for provider reference";
            item.ExceptionStatus = "open";
            return;
        }

        item.MatchedTransactionId = tx.Id;
        item.InternalAmount = tx.Amount;

        long amountDiff = Math.Abs(item.ProviderAmount - tx.Amount);
        long feeDiff = Math.Abs(item.ProviderFee - tx.FeeAmount);

        item.AmountDiscrepancy = amountDiff;
        item.FeeDiscrepancy = feeDiff;

        if (amountDiff == 0 && feeDiff == 0)
        {
            item.MatchStatus = "matched";
            item.ExceptionStatus = null;
        }
        else
        {
            item.MatchStatus = "disputed";
            item.ExceptionStatus = "open";
            item.DiscrepancyReason = BuildDiscrepancyReason(amountDiff, feeDiff);
        }
    }

    private static string BuildDiscrepancyReason(long amountDiff, long feeDiff)
    {
        var parts = new List<string>();
        if (amountDiff > 0) parts.Add($"Amount difference: {amountDiff}");
        if (feeDiff > 0) parts.Add($"Fee difference: {feeDiff}");
        return string.Join("; ", parts);
    }

    private static string DetermineStatementStatus(IList<ReconciliationItem> items)
    {
        if (!items.Any()) return "matched";
        bool anyDisputed = items.Any(i => i.MatchStatus == "disputed");
        bool anyUnmatched = items.Any(i => i.MatchStatus == "unmatched");
        bool allMatched = items.All(i => i.MatchStatus == "matched");

        if (allMatched) return "matched";
        if (anyDisputed || anyUnmatched) return "exception";
        return "partial";
    }

    private async Task<ReconciliationStatementDto> BuildStatementDtoAsync(
        ReconciliationStatement statement,
        CancellationToken cancellationToken)
    {
        var counts = await _dbContext.ReconciliationItems
            .AsNoTracking()
            .Where(i => i.StatementId == statement.Id)
            .GroupBy(i => i.MatchStatus)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        int matched = counts.FirstOrDefault(c => c.Status == "matched")?.Count ?? 0;
        int unmatched = counts.FirstOrDefault(c => c.Status == "unmatched")?.Count ?? 0;
        int disputed = counts.FirstOrDefault(c => c.Status == "disputed")?.Count ?? 0;

        return new ReconciliationStatementDto(
            statement.Id, statement.ProviderCode, statement.MerchantId, statement.Currency,
            statement.StatementDate, statement.PeriodStart, statement.PeriodEnd,
            statement.TotalAmountClaimed, statement.TotalFeesClaimed, statement.TotalLineItems,
            statement.Status, statement.SourceReference,
            matched, unmatched, disputed, statement.CreatedAtUtc);
    }

    private static ReconciliationItem MapToItem(
        ReconciliationLineItemDto line, Guid statementId, string providerCode, Guid? merchantId, string currency)
    {
        return new ReconciliationItem
        {
            StatementId = statementId,
            ProviderCode = providerCode,
            MerchantId = merchantId,
            ProviderTransactionId = line.ProviderTransactionId,
            ProviderReference = line.ProviderReference,
            ProviderAmount = line.ProviderAmount,
            ProviderFee = line.ProviderFee,
            Currency = currency,
            ProviderTransactionDate = line.ProviderTransactionDate,
            MatchStatus = "unmatched"
        };
    }

    private static ReconciliationItemDto MapToItemDto(ReconciliationItem i) => new(
        i.Id, i.StatementId,
        i.ProviderTransactionId ?? string.Empty,
        i.ProviderAmount, i.ProviderFee, i.Currency,
        i.ProviderTransactionDate, i.MatchStatus,
        i.MatchedTransactionId, i.InternalAmount,
        i.AmountDiscrepancy, i.FeeDiscrepancy,
        i.DiscrepancyReason, i.ExceptionStatus, i.Notes);

    private static void ValidateIngestRequest(IngestStatementRequestDto request)
    {
        if (string.IsNullOrWhiteSpace(request.ProviderCode))
            throw new DomainException(StatusCodes.Status400BadRequest, "reconciliation.invalid_provider", "Provider code is required.");

        if (request.PeriodEnd <= request.PeriodStart)
            throw new DomainException(StatusCodes.Status400BadRequest, "reconciliation.invalid_period", "Period end must be after period start.");
    }
}
