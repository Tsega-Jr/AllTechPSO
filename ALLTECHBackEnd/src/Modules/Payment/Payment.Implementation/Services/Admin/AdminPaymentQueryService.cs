using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Security;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;

namespace AllTech.Payments.Implementation.Services.Admin;

public sealed class AdminPaymentQueryService(
    PaymentDbContext db,
    ILedgerService ledgerService,
    IRiskService riskService,
    IEnvironmentContext? environmentContext = null) : IAdminPaymentQueryService
{
    // Admin reads are scoped to the caller's environment so sandbox (test-key) data never appears
    // in live views and the reverse. An unresolved environment is treated as live.
    private bool Sandbox => environmentContext?.IsSandbox == true;

    private IQueryable<Transaction> SandboxTransactions => db.Transactions.AsNoTracking().Where(t => t.IsSandbox == Sandbox);
    private IQueryable<PaymentIntent> SandboAllTechmentIntents => db.PaymentIntents.AsNoTracking().Where(i => i.IsSandbox == Sandbox);
    private IQueryable<PaymentAttempt> SandboAllTechmentAttempts => db.PaymentAttempts.AsNoTracking().Where(a => a.IsSandbox == Sandbox);
    private IQueryable<Payout> SandboAllTechouts => db.Payouts.AsNoTracking().Where(p => p.IsSandbox == Sandbox);
    private IQueryable<SettlementBatch> SandboxSettlementBatches => db.SettlementBatches.AsNoTracking().Where(b => b.IsSandbox == Sandbox);
    private IQueryable<LedgerAccount> SandboxLedgerAccounts => db.LedgerAccounts.AsNoTracking().Where(a => a.IsSandbox == Sandbox);
    private IQueryable<LedgerEntry> SandboxLedgerEntries => db.LedgerEntries.AsNoTracking().Where(e => e.IsSandbox == Sandbox);

    public async Task<PagedResult<AdminTransactionDto>> ListTransactionsAsync(AdminTransactionFilter filter, CancellationToken ct = default)
    {
        var (page, size) = AdminPaging.Normalize(filter.PageNumber, filter.PageSize);
        var query = ApplyTransactionFilters(SandboxTransactions, filter);
        var total = await query.CountAsync(ct);
        query = ApplyTransactionSort(query, filter.SortBy, filter.SortDirection);
        var rows = await query.Skip((page - 1) * size).Take(size).ToListAsync(ct);
        var mapped = await MapTransactionsAsync(rows, ct);
        return AdminPaging.Result(page, size, total, mapped);
    }

    public async Task<PagedResult<AdminPaymentAttemptListDto>> ListPaymentAttemptsAsync(AdminPaymentAttemptFilter filter, CancellationToken ct = default)
    {
        var (page, size) = AdminPaging.Normalize(filter.PageNumber, filter.PageSize);
        var query = db.PaymentAttempts.AsNoTracking().AsQueryable();

        if (filter.MerchantId is Guid merchantId)
            query = query.Where(a => a.MerchantId == merchantId);
        var status = filter.Status?.Trim();
        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(a => a.Status == status);
        var provider = filter.Provider?.Trim();
        if (!string.IsNullOrWhiteSpace(provider))
            query = query.Where(a => a.ProviderCode == provider);
        var currency = filter.Currency?.Trim();
        if (!string.IsNullOrWhiteSpace(currency))
            query = query.Where(a => a.Currency == currency);
        if (filter.StartDate is DateTime start)
            query = query.Where(a => a.StartedAt >= start);
        if (filter.EndDate is DateTime end)
            query = query.Where(a => a.StartedAt <= end);
        var type = filter.Type?.Trim();
        if (!string.IsNullOrWhiteSpace(type))
            query = query.Where(a => db.Transactions.Any(t =>
                (t.PaymentAttemptId == a.Id || t.PaymentIntentId == a.PaymentIntentId) &&
                t.Type == type));
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            query = query.Where(a =>
                (a.ProviderReference != null && a.ProviderReference.Contains(search)) ||
                (a.FailureCode != null && a.FailureCode.Contains(search)) ||
                (a.FailureMessage != null && a.FailureMessage.Contains(search)) ||
                db.PaymentIntents.Any(i => i.Id == a.PaymentIntentId &&
                    ((i.MerchantOrderId != null && i.MerchantOrderId.Contains(search)) ||
                     (i.Description != null && i.Description.Contains(search)))) ||
                db.Transactions.Any(t =>
                    (t.PaymentAttemptId == a.Id || t.PaymentIntentId == a.PaymentIntentId) &&
                    ((t.ProviderReference != null && t.ProviderReference.Contains(search)) ||
                     (t.Description != null && t.Description.Contains(search)))));
        }

        var total = await query.CountAsync(ct);
        var descending = AdminPaging.Desc(filter.SortDirection);
        query = ((filter.SortBy?.ToLowerInvariant()) switch
        {
            "amount" => descending ? query.OrderByDescending(a => a.Amount) : query.OrderBy(a => a.Amount),
            "status" => descending ? query.OrderByDescending(a => a.Status) : query.OrderBy(a => a.Status),
            "attemptnumber" => descending ? query.OrderByDescending(a => a.AttemptNumber) : query.OrderBy(a => a.AttemptNumber),
            _ => descending ? query.OrderByDescending(a => a.StartedAt) : query.OrderBy(a => a.StartedAt)
        }).ThenBy(a => a.Id);

        var attempts = await query.Skip((page - 1) * size).Take(size).ToListAsync(ct);
        var attemptIds = attempts.Select(a => a.Id).ToList();
        var intentIds = attempts.Select(a => a.PaymentIntentId).Distinct().ToList();
        var transactions = await db.Transactions.AsNoTracking()
            .Where(t => (t.PaymentAttemptId != null && attemptIds.Contains(t.PaymentAttemptId.Value)) ||
                        (t.PaymentIntentId != null && intentIds.Contains(t.PaymentIntentId.Value)))
            .OrderByDescending(t => t.CreatedAtUtc)
            .ToListAsync(ct);

        var transactionByAttempt = transactions
            .Where(t => t.PaymentAttemptId.HasValue)
            .GroupBy(t => t.PaymentAttemptId!.Value)
            .ToDictionary(g => g.Key, g => g.First());
        var transactionByIntent = transactions
            .Where(t => t.PaymentIntentId.HasValue)
            .GroupBy(t => t.PaymentIntentId!.Value)
            .ToDictionary(g => g.Key, g => g.First());

        var items = attempts.Select(attempt =>
        {
            if (!transactionByAttempt.TryGetValue(attempt.Id, out var transaction))
                transactionByIntent.TryGetValue(attempt.PaymentIntentId, out transaction);

            return new AdminPaymentAttemptListDto(
                attempt.Id,
                attempt.PaymentIntentId,
                attempt.MerchantId,
                attempt.ProviderCode,
                attempt.AttemptNumber,
                attempt.Status,
                attempt.Amount,
                attempt.Currency,
                attempt.ProviderReference,
                attempt.FailureCode,
                attempt.FailureMessage,
                attempt.StartedAt,
                attempt.CompletedAt,
                transaction?.Id,
                transaction?.Type,
                transaction?.Status,
                transaction?.ProviderReference,
                transaction?.Amount,
                transaction?.Currency,
                transaction?.CreatedAtUtc);
        }).ToList();

        return AdminPaging.Result(page, size, total, items);
    }

    public async Task<AdminTransactionDetailDto> GetTransactionAsync(Guid id, CancellationToken ct = default)
    {
        var tx = await SandboxTransactions.FirstOrDefaultAsync(t => t.Id == id, ct)
                 ?? throw NotFound("transaction.not_found", "Transaction was not found.");
        var dto = (await MapTransactionsAsync([tx], ct))[0];
        return new AdminTransactionDetailDto(
            dto,
            await GetTransactionAttemptsAsync(id, ct),
            await GetTransactionLedgerEntriesAsync(id, ct),
            await GetTransactionTimelineAsync(id, ct));
    }

    public async Task<IReadOnlyList<AdminPaymentAttemptDto>> GetTransactionAttemptsAsync(Guid id, CancellationToken ct = default)
    {
        var tx = await RequireTransaction(id, ct);
        IQueryable<PaymentAttempt> query = SandboAllTechmentAttempts;
        if (tx.PaymentAttemptId is Guid attemptId)
            query = query.Where(a => a.Id == attemptId || a.PaymentIntentId == tx.PaymentIntentId);
        else if (tx.PaymentIntentId is Guid intentId)
            query = query.Where(a => a.PaymentIntentId == intentId);
        else
            return [];

        var attempts = await query.OrderBy(a => a.AttemptNumber).ToListAsync(ct);
        return attempts.Select(MapAttempt).ToList();
    }

    public async Task<IReadOnlyList<AdminLedgerEntryDto>> GetTransactionLedgerEntriesAsync(Guid id, CancellationToken ct = default)
    {
        _ = await RequireTransaction(id, ct);
        return await GetLedgerEntriesForTransactionAsync(id, ct);
    }

    public async Task<IReadOnlyList<AdminTimelineEventDto>> GetTransactionTimelineAsync(Guid id, CancellationToken ct = default)
    {
        var tx = await RequireTransaction(id, ct);
        var events = new List<AdminTimelineEventDto>
        {
            new(tx.CreatedAtUtc, "created", tx.Status, tx.Description, null)
        };
        if (tx.AuthorizedAt is DateTime auth)
            events.Add(new(auth, "authorized", "authorized", null, null));
        if (tx.CapturedAt is DateTime cap)
            events.Add(new(cap, "captured", "captured", null, null));
        if (tx.ReversedAt is DateTime rev)
            events.Add(new(rev, "reversed", tx.Status, tx.FailureMessage, null));
        if (tx.UpdatedAtUtc is DateTime upd)
            events.Add(new(upd, "updated", tx.Status, tx.FailureMessage, null));
        return events.OrderBy(e => e.AtUtc).ToList();
    }

    public async Task ExportTransactionsAsync(AdminTransactionFilter filter, Stream output, CancellationToken ct = default)
    {
        await using var writer = new StreamWriter(output, new UTF8Encoding(false), leaveOpen: true);
        await writer.WriteLineAsync("id,merchantId,type,status,amount,currency,provider,providerReference,failureCode,createdAtUtc");
        var query = ApplyTransactionSort(
            ApplyTransactionFilters(SandboxTransactions, filter),
            filter.SortBy,
            filter.SortDirection);

        var skip = 0;
        while (true)
        {
            var batch = await query.Skip(skip).Take(AdminPaging.ExportBatchSize).ToListAsync(ct);
            if (batch.Count == 0)
                break;
            var mapped = await MapTransactionsAsync(batch, ct);
            foreach (var row in mapped)
            {
                await writer.WriteLineAsync(string.Join(',',
                    row.Id,
                    row.MerchantId,
                    Csv(row.Type),
                    Csv(row.Status),
                    row.Amount.ToString(CultureInfo.InvariantCulture),
                    Csv(row.Currency),
                    Csv(row.Provider),
                    Csv(row.ProviderReference),
                    Csv(row.FailureCode),
                    row.CreatedAtUtc.ToString("O")));
            }
            await writer.FlushAsync(ct);
            skip += batch.Count;
            if (batch.Count < AdminPaging.ExportBatchSize)
                break;
        }
    }

    public async Task<PagedResult<AdminPaymentIntentDto>> ListPaymentIntentsAsync(AdminTransactionFilter filter, CancellationToken ct = default)
    {
        var (page, size) = AdminPaging.Normalize(filter.PageNumber, filter.PageSize);
        var query = SandboAllTechmentIntents.AsQueryable();
        if (filter.MerchantId is Guid mid) query = query.Where(i => i.MerchantId == mid);
        if (!string.IsNullOrWhiteSpace(filter.Status)) query = query.Where(i => i.Status == filter.Status);
        if (!string.IsNullOrWhiteSpace(filter.Currency)) query = query.Where(i => i.Currency == filter.Currency);
        if (!string.IsNullOrWhiteSpace(filter.Provider)) query = query.Where(i => i.PreferredProvider == filter.Provider);
        if (filter.MinAmount is long min) query = query.Where(i => i.Amount >= min);
        if (filter.MaxAmount is long max) query = query.Where(i => i.Amount <= max);
        if (filter.StartDate is DateTime start) query = query.Where(i => i.CreatedAtUtc >= start);
        if (filter.EndDate is DateTime end) query = query.Where(i => i.CreatedAtUtc <= end);
        if (!string.IsNullOrWhiteSpace(filter.Reference))
        {
            var r = filter.Reference.Trim();
            query = query.Where(i => i.MerchantOrderId == r || i.IdempotencyKey == r || i.Id.ToString() == r);
        }
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var s = filter.Search.Trim();
            query = query.Where(i => (i.MerchantOrderId != null && i.MerchantOrderId.Contains(s))
                                  || (i.Description != null && i.Description.Contains(s)));
        }

        var total = await query.CountAsync(ct);
        query = AdminPaging.Desc(filter.SortDirection)
            ? query.OrderByDescending(i => i.CreatedAtUtc)
            : query.OrderBy(i => i.CreatedAtUtc);
        var rows = await query.Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return AdminPaging.Result(page, size, total, rows.Select(MapIntent).ToList());
    }

    public async Task<AdminPaymentIntentDto> GetPaymentIntentAsync(Guid id, CancellationToken ct = default)
    {
        var intent = await SandboAllTechmentIntents.FirstOrDefaultAsync(i => i.Id == id, ct)
                     ?? throw NotFound("intent.not_found", "Payment intent was not found.");
        return MapIntent(intent);
    }

    public async Task<IReadOnlyList<AdminTransactionDto>> GetPaymentIntentTransactionsAsync(Guid id, CancellationToken ct = default)
    {
        _ = await SandboAllTechmentIntents.FirstOrDefaultAsync(i => i.Id == id, ct)
            ?? throw NotFound("intent.not_found", "Payment intent was not found.");
        var rows = await SandboxTransactions
            .Where(t => t.PaymentIntentId == id)
            .OrderByDescending(t => t.CreatedAtUtc)
            .ToListAsync(ct);
        return await MapTransactionsAsync(rows, ct);
    }

    public async Task<IReadOnlyList<AdminTimelineEventDto>> GetPaymentIntentTimelineAsync(Guid id, CancellationToken ct = default)
    {
        var intent = await SandboAllTechmentIntents.FirstOrDefaultAsync(i => i.Id == id, ct)
                     ?? throw NotFound("intent.not_found", "Payment intent was not found.");
        var events = new List<AdminTimelineEventDto>
        {
            new(intent.CreatedAtUtc, "created", intent.Status, intent.Description, null)
        };
        if (intent.ExpiresAt is DateTime exp)
            events.Add(new(exp, "expires", intent.Status == "expired" ? "expired" : intent.Status,
                intent.Status == "expired" ? "Intent expired" : null, null));
        var attempts = await SandboAllTechmentAttempts
            .Where(a => a.PaymentIntentId == id)
            .OrderBy(a => a.AttemptNumber)
            .ToListAsync(ct);
        events.AddRange(attempts.Select(a =>
            new AdminTimelineEventDto(a.CompletedAt ?? a.StartedAt, $"attempt_{a.AttemptNumber}", a.Status, a.FailureMessage, null)));
        return events.OrderBy(e => e.AtUtc).ToList();
    }

    public async Task<PagedResult<AdminRefundDto>> ListRefundsAsync(AdminRefundFilter filter, CancellationToken ct = default)
    {
        var (page, size) = AdminPaging.Normalize(filter.PageNumber, filter.PageSize);
        var query = SandboxTransactions.Where(t => t.Type == "refund");
        if (filter.MerchantId is Guid mid) query = query.Where(t => t.MerchantId == mid);
        if (filter.PaymentIntentId is Guid iid) query = query.Where(t => t.PaymentIntentId == iid);
        if (filter.TransactionId is Guid tid) query = query.Where(t => t.Id == tid || t.PaymentIntentId != null);
        if (!string.IsNullOrWhiteSpace(filter.Status)) query = query.Where(t => t.Status == filter.Status);
        if (filter.StartDate is DateTime start) query = query.Where(t => t.CreatedAtUtc >= start);
        if (filter.EndDate is DateTime end) query = query.Where(t => t.CreatedAtUtc <= end);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var s = filter.Search.Trim();
            query = query.Where(t => (t.ProviderReference != null && t.ProviderReference.Contains(s))
                                  || (t.Description != null && t.Description.Contains(s)));
        }

        if (filter.TransactionId is Guid originalId)
        {
            var original = await SandboxTransactions.FirstOrDefaultAsync(t => t.Id == originalId, ct);
            if (original?.PaymentIntentId is Guid intentId)
                query = SandboxTransactions.Where(t => t.Type == "refund" && t.PaymentIntentId == intentId);
        }

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(t => t.CreatedAtUtc).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        var items = new List<AdminRefundDto>();
        foreach (var row in rows)
            items.Add(await MapRefundAsync(row, ct));
        return AdminPaging.Result(page, size, total, items);
    }

    public async Task<AdminRefundDto> GetRefundAsync(Guid id, CancellationToken ct = default)
    {
        var refund = await SandboxTransactions.FirstOrDefaultAsync(t => t.Id == id && t.Type == "refund", ct)
                     ?? throw NotFound("refund.not_found", "Refund was not found.");
        return await MapRefundAsync(refund, ct);
    }

    public async Task<IReadOnlyList<AdminRefundDto>> GetTransactionRefundsAsync(Guid transactionId, CancellationToken ct = default)
    {
        var original = await RequireTransaction(transactionId, ct);
        var intentId = original.PaymentIntentId;
        var rows = await SandboxTransactions
            .Where(t => t.Type == "refund" && (t.Id == transactionId || (intentId != null && t.PaymentIntentId == intentId)))
            .OrderByDescending(t => t.CreatedAtUtc)
            .ToListAsync(ct);
        var items = new List<AdminRefundDto>();
        foreach (var row in rows)
            items.Add(await MapRefundAsync(row, ct));
        return items;
    }

    public async Task<AdminFinancialSummaryDto> GetRefundSummaryAsync(CancellationToken ct = default)
        => await SummarizeAsync(SandboxTransactions.Where(t => t.Type == "refund"), t => t.Status, t => t.Amount, t => t.Currency, ct);

    public async Task<PagedResult<AdminPayoutDto>> ListPayoutsAsync(AdminPayoutFilter filter, CancellationToken ct = default)
    {
        var (page, size) = AdminPaging.Normalize(filter.PageNumber, filter.PageSize);
        var query = SandboAllTechouts.AsQueryable();
        if (filter.MerchantId is Guid mid) query = query.Where(p => p.MerchantId == mid);
        if (!string.IsNullOrWhiteSpace(filter.Status)) query = query.Where(p => p.Status == filter.Status);
        if (!string.IsNullOrWhiteSpace(filter.Currency)) query = query.Where(p => p.Currency == filter.Currency);
        if (filter.StartDate is DateTime start) query = query.Where(p => p.CreatedAtUtc >= start);
        if (filter.EndDate is DateTime end) query = query.Where(p => p.CreatedAtUtc <= end);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var s = filter.Search.Trim();
            query = query.Where(p => (p.ProviderReference != null && p.ProviderReference.Contains(s))
                                  || (p.BankFileReference != null && p.BankFileReference.Contains(s)));
        }

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(p => p.CreatedAtUtc).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        var items = new List<AdminPayoutDto>();
        foreach (var row in rows)
            items.Add(await MapPayoutAsync(row, includeBalance: false, ct));
        return AdminPaging.Result(page, size, total, items);
    }

    public async Task<AdminPayoutDto> GetPayoutAsync(Guid id, CancellationToken ct = default)
    {
        var payout = await SandboAllTechouts.FirstOrDefaultAsync(p => p.Id == id, ct)
                     ?? throw NotFound("payout.not_found", "Payout was not found.");
        return await MapPayoutAsync(payout, includeBalance: true, ct);
    }

    public async Task<IReadOnlyList<AdminPayoutAttemptDto>> GetPayoutAttemptsAsync(Guid id, CancellationToken ct = default)
    {
        var payout = await SandboAllTechouts.FirstOrDefaultAsync(p => p.Id == id, ct)
                     ?? throw NotFound("payout.not_found", "Payout was not found.");
        return
        [
            new AdminPayoutAttemptDto(
                payout.Id,
                payout.Status,
                payout.ProviderReference ?? payout.BankFileReference,
                payout.FailureReason,
                payout.UpdatedAtUtc ?? payout.CreatedAtUtc)
        ];
    }

    public async Task<IReadOnlyList<AdminTimelineEventDto>> GetPayoutTimelineAsync(Guid id, CancellationToken ct = default)
    {
        var payout = await SandboAllTechouts.FirstOrDefaultAsync(p => p.Id == id, ct)
                     ?? throw NotFound("payout.not_found", "Payout was not found.");
        var events = new List<AdminTimelineEventDto>
        {
            new(payout.CreatedAtUtc, "created", payout.Status, payout.RequiresComplianceHold ? "compliance_hold" : null, null)
        };
        if (payout.UpdatedAtUtc is DateTime upd)
            events.Add(new(upd, "updated", payout.Status, payout.FailureReason, null));
        return events;
    }

    public async Task<AdminFinancialSummaryDto> GetPayoutSummaryAsync(CancellationToken ct = default)
        => await SummarizeAsync(SandboAllTechouts, p => p.Status, p => p.Amount, p => p.Currency, ct);

    public async Task<PagedResult<AdminSettlementDto>> ListSettlementsAsync(AdminSettlementFilter filter, CancellationToken ct = default)
    {
        var (page, size) = AdminPaging.Normalize(filter.PageNumber, filter.PageSize);
        var query = SandboxSettlementBatches.AsQueryable();
        if (filter.MerchantId is Guid mid) query = query.Where(b => b.MerchantId == mid);
        if (!string.IsNullOrWhiteSpace(filter.Status) && Enum.TryParse<SettlementBatchStatus>(filter.Status, true, out var st))
            query = query.Where(b => b.Status == st);
        if (filter.StartDate is DateTime start) query = query.Where(b => b.PeriodStartUtc >= start);
        if (filter.EndDate is DateTime end) query = query.Where(b => b.PeriodEndUtc <= end);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var s = filter.Search.Trim();
            query = query.Where(b => b.BatchReference.Contains(s));
        }

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(b => b.CreatedAtUtc).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return AdminPaging.Result(page, size, total, rows.Select(MapSettlement).ToList());
    }

    public async Task<AdminSettlementDto> GetSettlementAsync(Guid id, CancellationToken ct = default)
        => MapSettlement(await RequireSettlement(id, ct));

    public async Task<IReadOnlyList<AdminSettlementItemDto>> GetSettlementItemsAsync(Guid id, CancellationToken ct = default)
    {
        _ = await RequireSettlement(id, ct);
        return await db.SettlementBatchItems.AsNoTracking()
            .Where(i => i.SettlementBatchId == id)
            .Select(i => new AdminSettlementItemDto(i.Id, i.PaymentAttemptId, i.AmountMinorUnits, i.FeeAmountMinorUnits, i.Currency))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<AdminTimelineEventDto>> GetSettlementTimelineAsync(Guid id, CancellationToken ct = default)
    {
        var batch = await RequireSettlement(id, ct);
        return
        [
            new AdminTimelineEventDto(batch.CreatedAtUtc, "created", batch.Status.ToString(), batch.BatchReference, null),
            new AdminTimelineEventDto(batch.UpdatedAtUtc ?? batch.CreatedAtUtc, "status", batch.Status.ToString(), null, null)
        ];
    }

    public async Task<AdminFinancialSummaryDto> GetSettlementSummaryAsync(CancellationToken ct = default)
    {
        var rows = await SandboxSettlementBatches.Select(b => new { b.Status, b.NetAmountMinorUnits, b.Currency }).ToListAsync(ct);
        var byStatus = rows.GroupBy(r => r.Status.ToString()).ToDictionary(g => g.Key, g => g.Count());
        return new AdminFinancialSummaryDto(rows.Count, rows.Sum(r => r.NetAmountMinorUnits), rows.FirstOrDefault()?.Currency ?? "ETB", byStatus);
    }

    public async Task<PagedResult<AdminLedgerAccountDto>> ListLedgerAccountsAsync(AdminPageQuery query, Guid? merchantId, string? currency, CancellationToken ct = default)
    {
        var (page, size) = AdminPaging.Normalize(query.PageNumber, query.PageSize);
        var q = SandboxLedgerAccounts.AsQueryable();
        if (merchantId is Guid mid) q = q.Where(a => a.MerchantId == mid);
        if (!string.IsNullOrWhiteSpace(currency)) q = q.Where(a => a.Currency == currency);
        var total = await q.CountAsync(ct);
        var accounts = await q.OrderBy(a => a.Name).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        var items = new List<AdminLedgerAccountDto>();
        foreach (var account in accounts)
            items.Add(await MapAccountAsync(account, ct));
        return AdminPaging.Result(page, size, total, items);
    }

    public async Task<AdminLedgerAccountDto> GetLedgerAccountAsync(Guid id, CancellationToken ct = default)
    {
        var account = await SandboxLedgerAccounts.FirstOrDefaultAsync(a => a.Id == id, ct)
                      ?? throw NotFound("ledger.account_not_found", "Ledger account was not found.");
        return await MapAccountAsync(account, ct);
    }

    public async Task<PagedResult<AdminLedgerEntryDto>> ListLedgerEntriesAsync(AdminLedgerEntryFilter filter, CancellationToken ct = default)
    {
        var (page, size) = AdminPaging.Normalize(filter.PageNumber, filter.PageSize);
        var query = SandboxLedgerEntries.AsQueryable();
        if (filter.AccountId is Guid aid) query = query.Where(e => e.AccountId == aid);
        if (filter.TransactionId is Guid tid) query = query.Where(e => e.TransactionId == tid);
        if (!string.IsNullOrWhiteSpace(filter.EntryType)) query = query.Where(e => e.EntryType == filter.EntryType);
        if (!string.IsNullOrWhiteSpace(filter.Currency)) query = query.Where(e => e.Currency == filter.Currency);
        if (filter.StartDate is DateTime start) query = query.Where(e => e.CreatedAtUtc >= start);
        if (filter.EndDate is DateTime end) query = query.Where(e => e.CreatedAtUtc <= end);
        if (filter.MerchantId is Guid mid)
        {
            var accountIds = SandboxLedgerAccounts.Where(a => a.MerchantId == mid).Select(a => a.Id);
            query = query.Where(e => accountIds.Contains(e.AccountId));
        }

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(e => e.CreatedAtUtc).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return AdminPaging.Result(page, size, total, await MapEntriesAsync(rows, ct));
    }

    public async Task<AdminLedgerEntryDto> GetLedgerEntryAsync(Guid id, CancellationToken ct = default)
    {
        var entry = await SandboxLedgerEntries.FirstOrDefaultAsync(e => e.Id == id, ct)
                    ?? throw NotFound("ledger.entry_not_found", "Ledger entry was not found.");
        return (await MapEntriesAsync([entry], ct))[0];
    }

    public async Task<IReadOnlyList<AdminLedgerEntryDto>> GetLedgerEntriesForTransactionAsync(Guid transactionId, CancellationToken ct = default)
    {
        var rows = await SandboxLedgerEntries.Where(e => e.TransactionId == transactionId).OrderBy(e => e.CreatedAtUtc).ToListAsync(ct);
        return await MapEntriesAsync(rows, ct);
    }

    public Task<MerchantLedgerBalanceDto> GetMerchantLedgerBalanceAsync(Guid merchantId, string currency, CancellationToken ct = default)
        => ledgerService.GetMerchantBalanceAsync(merchantId, currency, ct);

    public async Task<PagedResult<AdminReconciliationRunDto>> ListReconciliationRunsAsync(AdminPageQuery query, string? status, string? providerCode, CancellationToken ct = default)
    {
        var (page, size) = AdminPaging.Normalize(query.PageNumber, query.PageSize);
        var q = db.ReconciliationStatements.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(s => s.Status == status);
        if (!string.IsNullOrWhiteSpace(providerCode)) q = q.Where(s => s.ProviderCode == providerCode);
        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(s => s.CreatedAtUtc).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        var items = new List<AdminReconciliationRunDto>();
        foreach (var row in rows)
            items.Add(await MapRunAsync(row, ct));
        return AdminPaging.Result(page, size, total, items);
    }

    public async Task<AdminReconciliationRunDto> GetReconciliationRunAsync(Guid id, CancellationToken ct = default)
        => await MapRunAsync(await RequireStatement(id, ct), ct);

    public async Task<IReadOnlyList<AdminReconciliationExceptionDto>> GetReconciliationRunItemsAsync(Guid id, string? matchStatus, CancellationToken ct = default)
    {
        _ = await RequireStatement(id, ct);
        var q = db.ReconciliationItems.AsNoTracking().Where(i => i.StatementId == id);
        if (!string.IsNullOrWhiteSpace(matchStatus)) q = q.Where(i => i.MatchStatus == matchStatus);
        var rows = await q.OrderBy(i => i.CreatedAtUtc).ToListAsync(ct);
        return rows.Select(MapException).ToList();
    }

    public async Task<PagedResult<AdminReconciliationExceptionDto>> ListReconciliationExceptionsAsync(AdminPageQuery query, string? status, CancellationToken ct = default)
    {
        var (page, size) = AdminPaging.Normalize(query.PageNumber, query.PageSize);
        var q = db.ReconciliationItems.AsNoTracking().Where(i => i.MatchStatus != "matched" || i.ExceptionStatus != null);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(i => i.ExceptionStatus == status);
        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(i => i.CreatedAtUtc).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return AdminPaging.Result(page, size, total, rows.Select(MapException).ToList());
    }

    public async Task<AdminReconciliationExceptionDto> GetReconciliationExceptionAsync(Guid id, CancellationToken ct = default)
    {
        var item = await db.ReconciliationItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct)
                   ?? throw NotFound("recon.exception_not_found", "Reconciliation exception was not found.");
        return MapException(item);
    }

    public async Task<AdminFinancialSummaryDto> GetReconciliationSummaryAsync(CancellationToken ct = default)
        => await SummarizeAsync(db.ReconciliationStatements.AsNoTracking(), s => s.Status, s => s.TotalAmountClaimed, s => s.Currency, ct);

    public async Task<IReadOnlyList<AdminFeeInvoiceDto>> ListFeeInvoicesAsync(CancellationToken ct = default)
    {
        var rows = await db.MerchantFeeInvoices.AsNoTracking().OrderByDescending(i => i.IssuedAt).Take(200).ToListAsync(ct);
        return rows.Select(i => new AdminFeeInvoiceDto(
            i.Id, i.InvoiceNumber, i.MerchantId, i.SettlementBatchId, i.FeeAmount, i.VatAmount, i.TotalAmount, i.Currency, i.Status, i.IssuedAt)).ToList();
    }

    public async Task<PagedResult<AdminDisputeDto>> ListDisputesAsync(AdminPageQuery query, string? status, CancellationToken ct = default)
    {
        var (page, size) = AdminPaging.Normalize(query.PageNumber, query.PageSize);
        var q = db.RiskCases.AsNoTracking().Where(c => c.CaseType == "dispute" || c.CaseType == "chargeback");
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(c => c.Status == status);
        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(c => c.CreatedAtUtc).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return AdminPaging.Result(page, size, total, rows.Select(MapDispute).ToList());
    }

    public async Task<AdminDisputeDto> GetDisputeAsync(Guid id, CancellationToken ct = default)
        => MapDispute(await RequireCase(id, ct));

    public async Task<IReadOnlyList<AdminTimelineEventDto>> GetDisputeTimelineAsync(Guid id, CancellationToken ct = default)
    {
        var riskCase = await RequireCase(id, ct);
        var events = new List<AdminTimelineEventDto> { new(riskCase.CreatedAtUtc, "opened", riskCase.Status, riskCase.Description, null) };
        if (riskCase.ResolvedAtUtc is DateTime resolved)
            events.Add(new(resolved, "resolved", riskCase.Status, riskCase.ResolutionNote, null));
        return events;
    }

    public Task<IReadOnlyList<RiskRuleDto>> ListRiskRulesAsync(CancellationToken ct = default)
        => riskService.GetRiskRulesAsync(null, ct);

    public async Task<PagedResult<AdminRiskAlertDto>> ListRiskAlertsAsync(AdminPageQuery query, CancellationToken ct = default)
    {
        var (page, size) = AdminPaging.Normalize(query.PageNumber, query.PageSize);
        var q = db.SanctionsScreenings.AsNoTracking();
        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(s => s.ScreenedAt).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return AdminPaging.Result(page, size, total, rows.Select(MapAlert).ToList());
    }

    public async Task<AdminRiskAlertDto> GetRiskAlertAsync(Guid id, CancellationToken ct = default)
    {
        var row = await db.SanctionsScreenings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct)
                  ?? throw NotFound("risk.alert_not_found", "Risk alert was not found.");
        return MapAlert(row);
    }

    public async Task<PagedResult<AdminDisputeDto>> ListRiskInvestigationsAsync(AdminPageQuery query, CancellationToken ct = default)
    {
        var (page, size) = AdminPaging.Normalize(query.PageNumber, query.PageSize);
        var q = db.RiskCases.AsNoTracking().Where(c => c.Status == "open" || c.Status == "under_review");
        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(c => c.CreatedAtUtc).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return AdminPaging.Result(page, size, total, rows.Select(MapDispute).ToList());
    }

    public async Task<PagedResult<AdminFinancialExceptionDto>> ListFinancialExceptionsAsync(AdminPageQuery query, string? status, CancellationToken ct = default)
    {
        var (page, size) = AdminPaging.Normalize(query.PageNumber, query.PageSize);
        var recon = await db.ReconciliationItems.AsNoTracking()
            .Where(i => i.ExceptionStatus != null && i.ExceptionStatus != "resolved")
            .ToListAsync(ct);
        var payouts = await SandboAllTechouts
            .Where(p => p.Status == "in_transit" || (p.RequiresComplianceHold && p.Status == "pending_approval"))
            .ToListAsync(ct);

        var combined = recon
            .Select(i => new AdminFinancialExceptionDto(i.Id, "settlement_discrepancy", i.ExceptionStatus ?? "open", i.MerchantId, i.StatementId, i.DiscrepancyReason, ParseAssignee(i.Notes), i.CreatedAtUtc))
            .Concat(payouts.Select(p => new AdminFinancialExceptionDto(
                p.Id,
                p.Status == "in_transit" ? "provider_timeout_unknown_outcome" : "suspicious_payout",
                p.Status, p.MerchantId, p.Id, p.FailureReason, null, p.CreatedAtUtc)))
            .Where(e => string.IsNullOrWhiteSpace(status) || e.Status == status)
            .OrderByDescending(e => e.CreatedAtUtc)
            .ToList();

        var total = combined.Count;
        var rows = combined.Skip((page - 1) * size).Take(size).ToList();
        return AdminPaging.Result(page, size, total, rows);
    }

    public async Task<AdminFinancialExceptionDto> GetFinancialExceptionAsync(Guid id, CancellationToken ct = default)
    {
        var recon = await db.ReconciliationItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct);
        if (recon != null)
            return new AdminFinancialExceptionDto(recon.Id, "settlement_discrepancy", recon.ExceptionStatus ?? recon.MatchStatus, recon.MerchantId, recon.StatementId, recon.DiscrepancyReason, ParseAssignee(recon.Notes), recon.CreatedAtUtc);

        var payout = await SandboAllTechouts.FirstOrDefaultAsync(p => p.Id == id, ct)
                     ?? throw NotFound("exception.not_found", "Financial exception was not found.");
        var kind = payout.Status == "in_transit" ? "provider_timeout_unknown_outcome" : "suspicious_payout";
        return new AdminFinancialExceptionDto(payout.Id, kind, payout.Status, payout.MerchantId, payout.Id, payout.FailureReason, null, payout.CreatedAtUtc);
    }

    public async Task<AdminFinancialSummaryDto> GetRiskSummaryAsync(CancellationToken ct = default)
    {
        var openRules = await db.RiskRules.AsNoTracking().CountAsync(r => r.Status == "active", ct);
        var openCases = await db.RiskCases.AsNoTracking().CountAsync(c => c.Status == "open" || c.Status == "under_review", ct);
        var openFlags = await db.SanctionsScreenings.AsNoTracking().CountAsync(s => s.ReviewedAt == null && s.Result != "clear", ct);
        return new AdminFinancialSummaryDto(
            openCases + openFlags,
            0,
            "ETB",
            new Dictionary<string, int>
            {
                ["active_rules"] = openRules,
                ["open_cases"] = openCases,
                ["open_alerts"] = openFlags
            });
    }

    public async Task<IReadOnlyList<AdminRoutingRuleDto>> ListRoutingRulesAsync(CancellationToken ct = default)
    {
        var rows = await db.RoutingRules.AsNoTracking().OrderBy(r => r.Priority).ToListAsync(ct);
        return rows.Select(MapRouting).ToList();
    }

    public async Task<AdminRoutingRuleDto> GetRoutingRuleAsync(Guid id, CancellationToken ct = default)
    {
        var row = await db.RoutingRules.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct)
                  ?? throw NotFound("routing.not_found", "Routing rule was not found.");
        return MapRouting(row);
    }

    public Task<IReadOnlyList<AdminJobDto>> ListJobsAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<AdminJobDto>>(JobCatalog());

    public Task<AdminJobDto> GetJobAsync(string id, CancellationToken ct = default)
    {
        var job = JobCatalog().FirstOrDefault(j => string.Equals(j.Id, id, StringComparison.OrdinalIgnoreCase))
                  ?? throw NotFound("job.not_found", "Background job was not found.");
        return Task.FromResult(job);
    }

    public async Task<IReadOnlyList<AdminJobExecutionDto>> GetJobExecutionsAsync(string id, CancellationToken ct = default)
    {
        _ = await GetJobAsync(id, ct);
        if (string.Equals(id, "payment-outbox-processor", StringComparison.OrdinalIgnoreCase))
        {
            var rows = await db.OutboxMessages.AsNoTracking().OrderByDescending(m => m.CreatedAtUtc).Take(100).ToListAsync(ct);
            return rows.Select(MapExecution).ToList();
        }

        return [];
    }

    public async Task<IReadOnlyList<AdminJobExecutionDto>> ListFailedJobsAsync(CancellationToken ct = default)
    {
        var rows = await db.OutboxMessages.AsNoTracking()
            .Where(m => m.Status == "failed" || m.Status == "dead")
            .OrderByDescending(m => m.CreatedAtUtc)
            .Take(100)
            .ToListAsync(ct);
        return rows.Select(MapExecution).ToList();
    }

    public Task<IReadOnlyList<AdminJobDto>> ListPayoutSchedulesAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<AdminJobDto>>([]);

    public Task<IReadOnlyList<AdminJobDto>> ListSettlementSchedulesAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<AdminJobDto>>(
        [
            new AdminJobDto("nightly-settlement", "Nightly settlement", "hosted_service", "running", "02:00 UTC daily",
                "Configured in NightlySettlementJob. Mutating schedules is not supported.")
        ]);

    public Task<IReadOnlyList<AdminJobDto>> ListReconciliationSchedulesAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<AdminJobDto>>([]);

    private IQueryable<Transaction> ApplyTransactionFilters(IQueryable<Transaction> query, AdminTransactionFilter filter)
    {
        if (filter.MerchantId is Guid mid) query = query.Where(t => t.MerchantId == mid);
        if (!string.IsNullOrWhiteSpace(filter.Status)) query = query.Where(t => t.Status == filter.Status);
        if (!string.IsNullOrWhiteSpace(filter.Currency)) query = query.Where(t => t.Currency == filter.Currency);
        if (!string.IsNullOrWhiteSpace(filter.Type)) query = query.Where(t => t.Type == filter.Type);
        if (filter.MinAmount is long min) query = query.Where(t => t.Amount >= min);
        if (filter.MaxAmount is long max) query = query.Where(t => t.Amount <= max);
        if (filter.StartDate is DateTime start) query = query.Where(t => t.CreatedAtUtc >= start);
        if (filter.EndDate is DateTime end) query = query.Where(t => t.CreatedAtUtc <= end);
        if (!string.IsNullOrWhiteSpace(filter.FailureReason))
        {
            var reason = filter.FailureReason.Trim();
            query = query.Where(t => (t.FailureMessage != null && t.FailureMessage.Contains(reason))
                                  || (t.FailureCode != null && t.FailureCode.Contains(reason)));
        }
        if (!string.IsNullOrWhiteSpace(filter.Reference))
        {
            var r = filter.Reference.Trim();
            query = query.Where(t => t.ProviderReference == r || t.IdempotencyKey == r || t.Id.ToString() == r);
        }
        if (!string.IsNullOrWhiteSpace(filter.CustomerReference))
        {
            var cref = filter.CustomerReference.Trim();
            query = query.Where(t => t.CustomerId != null && (
                db.Customers.Any(c => c.Id == t.CustomerId && (c.ExternalRef == cref || c.Email == cref))));
        }
        if (!string.IsNullOrWhiteSpace(filter.Provider))
        {
            var provider = filter.Provider.Trim();
            query = query.Where(t =>
                db.PaymentAttempts.Any(a => a.Id == t.PaymentAttemptId && a.ProviderCode == provider)
                || db.PaymentIntents.Any(i => i.Id == t.PaymentIntentId && i.PreferredProvider == provider));
        }
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var s = filter.Search.Trim();
            query = query.Where(t => (t.ProviderReference != null && t.ProviderReference.Contains(s))
                                  || (t.Description != null && t.Description.Contains(s))
                                  || (t.FailureMessage != null && t.FailureMessage.Contains(s)));
        }
        return query;
    }

    private static IQueryable<Transaction> ApplyTransactionSort(IQueryable<Transaction> query, string? sortBy, string? sortDirection)
    {
        var desc = AdminPaging.Desc(sortDirection);
        return (sortBy?.ToLowerInvariant()) switch
        {
            "amount" => desc ? query.OrderByDescending(t => t.Amount) : query.OrderBy(t => t.Amount),
            "status" => desc ? query.OrderByDescending(t => t.Status) : query.OrderBy(t => t.Status),
            _ => desc ? query.OrderByDescending(t => t.CreatedAtUtc) : query.OrderBy(t => t.CreatedAtUtc)
        };
    }

    private async Task<List<AdminTransactionDto>> MapTransactionsAsync(List<Transaction> rows, CancellationToken ct)
    {
        var attemptIds = rows.Where(r => r.PaymentAttemptId.HasValue).Select(r => r.PaymentAttemptId!.Value).Distinct().ToList();
        var intentIds = rows.Where(r => r.PaymentIntentId.HasValue).Select(r => r.PaymentIntentId!.Value).Distinct().ToList();
        var customerIds = rows.Where(r => r.CustomerId.HasValue).Select(r => r.CustomerId!.Value).Distinct().ToList();

        var attempts = await SandboAllTechmentAttempts
            .Where(a => attemptIds.Contains(a.Id))
            .Select(a => new { a.Id, a.ProviderCode })
            .ToListAsync(ct);
        var intents = await SandboAllTechmentIntents
            .Where(i => intentIds.Contains(i.Id))
            .Select(i => new { i.Id, i.PreferredProvider, i.MerchantOrderId })
            .ToListAsync(ct);
        var customers = await db.Customers.AsNoTracking()
            .Where(c => customerIds.Contains(c.Id))
            .Select(c => new { c.Id, c.ExternalRef, c.Email })
            .ToListAsync(ct);

        var attemptMap = attempts.ToDictionary(a => a.Id, a => a.ProviderCode);
        var intentMap = intents.ToDictionary(i => i.Id);
        var customerMap = customers.ToDictionary(c => c.Id);

        return rows.Select(t =>
        {
            string? provider = null;
            if (t.PaymentAttemptId is Guid aid && attemptMap.TryGetValue(aid, out var code))
                provider = code;
            else if (t.PaymentIntentId is Guid iid && intentMap.TryGetValue(iid, out var intent))
                provider = intent.PreferredProvider;

            string? customerRef = null;
            if (t.CustomerId is Guid cid && customerMap.TryGetValue(cid, out var customer))
                customerRef = customer.ExternalRef ?? ContactMasking.MaskEmail(customer.Email);

            return new AdminTransactionDto(
                t.Id, t.MerchantId, t.PaymentIntentId, t.PaymentAttemptId, t.CustomerId, customerRef,
                t.Type, t.Status, t.Amount, t.Currency, t.AmountRefunded, t.FeeAmount, provider,
                t.ProviderReference, t.FailureCode, t.FailureMessage, t.Description, t.SettledToLedger,
                t.CreatedAtUtc, t.AuthorizedAt, t.CapturedAt);
        }).ToList();
    }

    private async Task<AdminRefundDto> MapRefundAsync(Transaction refund, CancellationToken ct)
    {
        long originalAmount = 0;
        Guid? originalTxId = null;
        if (refund.PaymentIntentId is Guid intentId)
        {
            var intent = await SandboAllTechmentIntents.FirstOrDefaultAsync(i => i.Id == intentId, ct);
            originalAmount = intent?.Amount ?? 0;
            var charge = await SandboxTransactions
                .Where(t => t.PaymentIntentId == intentId && t.Type == "charge")
                .OrderBy(t => t.CreatedAtUtc)
                .FirstOrDefaultAsync(ct);
            originalTxId = charge?.Id;
            var succeeded = await SandboxTransactions
                .Where(t => t.PaymentIntentId == intentId && t.Type == "refund" && t.Status == "succeeded" && t.CreatedAtUtc <= refund.CreatedAtUtc)
                .SumAsync(t => (long?)t.Amount, ct) ?? 0;
            var remaining = Math.Max(0, originalAmount - succeeded);
            return new AdminRefundDto(
                refund.Id, originalTxId, intentId, refund.MerchantId, originalAmount, succeeded - (refund.Status == "succeeded" ? refund.Amount : 0),
                remaining, refund.Amount, refund.Currency, refund.Status, refund.Description, refund.ProviderReference, null,
                [new AdminTimelineEventDto(refund.CreatedAtUtc, "recorded", refund.Status, refund.Description, null)],
                refund.CreatedAtUtc);
        }

        return new AdminRefundDto(
            refund.Id, originalTxId, refund.PaymentIntentId ?? Guid.Empty, refund.MerchantId, originalAmount, 0, 0, refund.Amount,
            refund.Currency, refund.Status, refund.Description, refund.ProviderReference, null,
            [new AdminTimelineEventDto(refund.CreatedAtUtc, "recorded", refund.Status, refund.Description, null)],
            refund.CreatedAtUtc);
    }

    private async Task<AdminPayoutDto> MapPayoutAsync(Payout payout, bool includeBalance, CancellationToken ct)
    {
        long? balance = null;
        if (includeBalance)
            balance = (await ledgerService.GetMerchantBalanceAsync(payout.MerchantId, payout.Currency, ct)).AvailableBalance;

        return new AdminPayoutDto(
            payout.Id, payout.MerchantId, payout.Amount, payout.Currency, payout.Status, payout.DestinationType,
            AdminPaging.MaskBeneficiary(payout.DestinationType, payout.DestinationRef),
            balance, payout.ProviderReference, null, payout.RequiresComplianceHold, payout.FailureReason, payout.FailureReason,
            [new AdminTimelineEventDto(payout.CreatedAtUtc, "created", payout.Status, payout.FailureReason, null)],
            payout.CreatedAtUtc, payout.UpdatedAtUtc);
    }

    private static AdminSettlementDto MapSettlement(SettlementBatch b) => new(
        b.Id, b.MerchantId, b.BatchReference, b.PeriodStartUtc, b.PeriodEndUtc,
        b.GrossAmountMinorUnits, 0, 0, b.FeeAmountMinorUnits, 0, 0, b.NetAmountMinorUnits,
        b.ItemCount, b.Currency, b.Status.ToString(), null, b.CreatedAtUtc);

    private static AdminPaymentIntentDto MapIntent(PaymentIntent i) => new(
        i.Id, i.MerchantOrderId ?? i.Id.ToString("N")[..12].ToUpperInvariant(), i.MerchantId, i.CustomerId, i.Amount, i.Currency,
        i.Status, i.PreferredProvider, i.Status is "failed" or "canceled" ? i.Description : null,
        i.Status == "expired" ? "expired" : null, i.CreatedAtUtc, i.ExpiresAt);

    private static AdminPaymentAttemptDto MapAttempt(PaymentAttempt a) => new(
        a.Id, a.PaymentIntentId, a.MerchantId, a.ProviderCode, a.AttemptNumber, a.Status, a.Amount, a.Currency,
        a.ProviderReference, a.FailureCode, a.FailureMessage, a.StartedAt, a.CompletedAt);

    private async Task<AdminLedgerAccountDto> MapAccountAsync(LedgerAccount account, CancellationToken ct)
    {
        var entries = await SandboxLedgerEntries.Where(e => e.AccountId == account.Id).ToListAsync(ct);
        var debit = entries.Where(e => e.EntryType == "debit").Sum(e => e.Amount);
        var credit = entries.Where(e => e.EntryType == "credit").Sum(e => e.Amount);
        return new AdminLedgerAccountDto(account.Id, account.MerchantId, account.Type, account.Currency, account.Name, debit, credit, credit - debit);
    }

    private async Task<List<AdminLedgerEntryDto>> MapEntriesAsync(List<LedgerEntry> rows, CancellationToken ct)
    {
        var accountIds = rows.Select(r => r.AccountId).Distinct().ToList();
        var accounts = await SandboxLedgerAccounts.Where(a => accountIds.Contains(a.Id)).ToListAsync(ct);
        var map = accounts.ToDictionary(a => a.Id);
        return rows.Select(e =>
        {
            map.TryGetValue(e.AccountId, out var account);
            return new AdminLedgerEntryDto(
                e.Id, e.AccountId, account?.Type, account?.MerchantId, e.TransactionId, e.Amount, e.Currency,
                e.EntryType ?? "credit", e.Description, e.CreatedAtUtc, null);
        }).ToList();
    }

    private async Task<AdminReconciliationRunDto> MapRunAsync(ReconciliationStatement statement, CancellationToken ct)
    {
        var items = await db.ReconciliationItems.AsNoTracking().Where(i => i.StatementId == statement.Id).ToListAsync(ct);
        var matched = items.Count(i => i.MatchStatus == "matched");
        var unmatched = items.Count(i => i.MatchStatus == "unmatched");
        var duplicates = items.Count(i => i.MatchStatus == "duplicate");
        var missing = items.Count(i => i.DiscrepancyReason != null && i.DiscrepancyReason.Contains("No matching internal"));
        var actual = items.Where(i => i.InternalAmount != null).Sum(i => i.InternalAmount ?? 0);
        return new AdminReconciliationRunDto(
            statement.Id, statement.ProviderCode, statement.MerchantId, statement.Currency, statement.StatementDate,
            statement.PeriodStart, statement.PeriodEnd, statement.TotalAmountClaimed, actual, statement.TotalAmountClaimed - actual,
            statement.TotalLineItems, matched, unmatched, duplicates, missing, statement.Status, statement.SourceReference, statement.CreatedAtUtc);
    }

    private static AdminReconciliationExceptionDto MapException(ReconciliationItem i) => new(
        i.Id, i.StatementId, i.ProviderTransactionId, i.ProviderAmount, i.InternalAmount, i.AmountDiscrepancy,
        i.MatchStatus, i.ExceptionStatus, i.DiscrepancyReason, i.Notes, ParseAssignee(i.Notes), i.CreatedAtUtc);

    private static AdminDisputeDto MapDispute(RiskCase c) => new(
        c.Id, c.MerchantId, c.PaymentIntentId, c.CaseType, c.Status, c.Description, c.CreatedAtUtc, c.DeadlineUtc, c.ResolvedAtUtc);

    private static AdminRiskAlertDto MapAlert(SanctionsScreening s) => new(
        s.Id, "sanctions_screening", s.SubjectType, s.SubjectId, s.Result, s.MatchDetails, s.ScreenedAt, s.ReviewedAt == null && s.Result != "clear");

    private static AdminRoutingRuleDto MapRouting(RoutingRule r) => new(
        r.Id, r.Name, r.MerchantId, r.Priority, r.Status, r.Strategy, r.Conditions, r.ProviderOrder, r.CreatedAtUtc);

    private static AdminJobExecutionDto MapExecution(OutboxMessage m) => new(
        m.Id, "payment-outbox-processor", m.Status, m.Attempts, m.NextAttemptAtUtc, m.ProcessedAtUtc, m.LastError, m.CorrelationId);

    private static IReadOnlyList<AdminJobDto> JobCatalog() =>
    [
        new("nightly-settlement", "Nightly settlement", "hosted_service", "running", "02:00 UTC daily", "SettlementBatchService via NightlySettlementJob"),
        new("payment-outbox-processor", "Payment outbox processor", "hosted_service", "running", "continuous", "OutboxMessage dispatch with SKIP LOCKED")
    ];

    private static async Task<AdminFinancialSummaryDto> SummarizeAsync<T>(
        IQueryable<T> query,
        Func<T, string> status,
        Func<T, long> amount,
        Func<T, string> currency,
        CancellationToken ct)
    {
        var rows = await query.ToListAsync(ct);
        var byStatus = rows.GroupBy(status).ToDictionary(g => g.Key, g => g.Count());
        return new AdminFinancialSummaryDto(rows.Count, rows.Sum(amount), rows.Select(currency).FirstOrDefault() ?? "ETB", byStatus);
    }

    private async Task<Transaction> RequireTransaction(Guid id, CancellationToken ct) =>
        await SandboxTransactions.FirstOrDefaultAsync(t => t.Id == id, ct)
        ?? throw NotFound("transaction.not_found", "Transaction was not found.");

    private async Task<SettlementBatch> RequireSettlement(Guid id, CancellationToken ct) =>
        await SandboxSettlementBatches.FirstOrDefaultAsync(b => b.Id == id, ct)
        ?? throw NotFound("settlement.not_found", "Settlement was not found.");

    private async Task<ReconciliationStatement> RequireStatement(Guid id, CancellationToken ct) =>
        await db.ReconciliationStatements.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct)
        ?? throw NotFound("recon.run_not_found", "Reconciliation run was not found.");

    private async Task<RiskCase> RequireCase(Guid id, CancellationToken ct) =>
        await db.RiskCases.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct)
        ?? throw NotFound("dispute.not_found", "Dispute was not found.");

    private static string? ParseAssignee(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes) || !notes.StartsWith("assignee:", StringComparison.OrdinalIgnoreCase))
            return null;
        var rest = notes["assignee:".Length..];
        var pipe = rest.IndexOf('|');
        return pipe >= 0 ? rest[..pipe].Trim() : rest.Trim();
    }

    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var escaped = value.Replace("\"", "\"\"");
        return $"\"{escaped}\"";
    }

    private static DomainException NotFound(string code, string message) =>
        new(StatusCodes.Status404NotFound, code, message);
}
