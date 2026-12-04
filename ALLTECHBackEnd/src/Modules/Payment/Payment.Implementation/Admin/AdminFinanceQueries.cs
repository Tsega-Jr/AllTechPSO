using Microsoft.EntityFrameworkCore;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Http;

namespace AllTech.Payments.Implementation.Admin;

public interface IAdminFinanceQueries
{
    Task<PagedResult<AdminTransactionDto>> ListTransactionsAsync(AdminTransactionFilter filter, CancellationToken ct = default);
    Task<AdminTransactionDto?> GetTransactionAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<AdminPaymentAttemptDto>?> GetTransactionAttemptsAsync(Guid transactionId, CancellationToken ct = default);
    Task<IReadOnlyList<AdminLedgerEntryDto>?> GetTransactionLedgerEntriesAsync(Guid transactionId, CancellationToken ct = default);

    Task<PagedResult<AdminPaymentIntentDto>> ListPaymentIntentsAsync(AdminPaymentIntentFilter filter, CancellationToken ct = default);
    Task<AdminPaymentIntentDto?> GetPaymentIntentAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<AdminTransactionDto>?> GetPaymentIntentTransactionsAsync(Guid intentId, CancellationToken ct = default);

    Task<PagedResult<AdminPayoutDto>> ListPayoutsAsync(AdminPayoutFilter filter, CancellationToken ct = default);
    Task<AdminPayoutDto?> GetPayoutAsync(Guid id, CancellationToken ct = default);

    Task<PagedResult<AdminSettlementBatchDto>> ListSettlementsAsync(AdminSettlementFilter filter, CancellationToken ct = default);
    Task<AdminSettlementBatchDto?> GetSettlementAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<AdminSettlementItemDto>?> GetSettlementItemsAsync(Guid settlementId, CancellationToken ct = default);

    Task<PagedResult<AdminLedgerEntryDto>> ListLedgerEntriesAsync(AdminLedgerEntryFilter filter, CancellationToken ct = default);

    Task<PagedResult<AdminReconciliationRunDto>> ListReconciliationRunsAsync(string? status, AdminPageRequest? paging, CancellationToken ct = default);
    Task<AdminReconciliationRunDto?> GetReconciliationRunAsync(Guid id, CancellationToken ct = default);
    Task<PagedResult<AdminReconciliationExceptionDto>> ListReconciliationExceptionsAsync(AdminReconciliationExceptionFilter filter, CancellationToken ct = default);
}

/// <summary>
/// Read-only queries behind the admin finance screens. Every method is
/// no-tracking and never writes; state changes stay in the owning services.
/// </summary>
public sealed class AdminFinanceQueries(PaymentDbContext db) : IAdminFinanceQueries
{
    private const int DefaultPageSize = 25;
    private const int MaxPageSize = 200;

    // ── Transactions ──────────────────────────────────────────────────────

    public async Task<PagedResult<AdminTransactionDto>> ListTransactionsAsync(AdminTransactionFilter filter, CancellationToken ct = default)
    {
        var q = db.Transactions.AsNoTracking().AsQueryable();

        if (filter.MerchantId is { } merchantId) q = q.Where(t => t.MerchantId == merchantId);
        if (!string.IsNullOrWhiteSpace(filter.Status)) q = q.Where(t => t.Status == filter.Status);
        if (!string.IsNullOrWhiteSpace(filter.Type)) q = q.Where(t => t.Type == filter.Type);
        if (!string.IsNullOrWhiteSpace(filter.Currency)) q = q.Where(t => t.Currency == filter.Currency);
        if (filter.FromUtc is { } from) q = q.Where(t => t.CreatedAtUtc >= from);
        if (filter.ToUtc is { } to) q = q.Where(t => t.CreatedAtUtc <= to);
        if (filter.MinAmount is { } min) q = q.Where(t => t.Amount >= min);
        if (filter.MaxAmount is { } max) q = q.Where(t => t.Amount <= max);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var s = filter.Search.Trim();
            q = q.Where(t => t.ProviderReference == s || t.IdempotencyKey == s || (t.Description != null && t.Description.Contains(s)));
        }

        return await PageAsync(q.OrderByDescending(t => t.CreatedAtUtc), filter.Paging, t => ToDto(t), ct);
    }

    public async Task<AdminTransactionDto?> GetTransactionAsync(Guid id, CancellationToken ct = default)
    {
        var t = await db.Transactions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return t is null ? null : ToDto(t);
    }

    public async Task<IReadOnlyList<AdminPaymentAttemptDto>?> GetTransactionAttemptsAsync(Guid transactionId, CancellationToken ct = default)
    {
        var intentId = await db.Transactions.AsNoTracking()
            .Where(t => t.Id == transactionId)
            .Select(t => t.PaymentIntentId)
            .FirstOrDefaultAsync(ct);

        if (intentId is null) return null;

        var attempts = await db.PaymentAttempts.AsNoTracking()
            .Where(a => a.PaymentIntentId == intentId.Value)
            .OrderBy(a => a.AttemptNumber)
            .ToListAsync(ct);

        return attempts.Select(ToDto).ToList();
    }

    public async Task<IReadOnlyList<AdminLedgerEntryDto>?> GetTransactionLedgerEntriesAsync(Guid transactionId, CancellationToken ct = default)
    {
        var exists = await db.Transactions.AsNoTracking().AnyAsync(t => t.Id == transactionId, ct);
        if (!exists) return null;

        var entries = await db.LedgerEntries.AsNoTracking()
            .Where(e => e.TransactionId == transactionId)
            .OrderBy(e => e.CreatedAtUtc)
            .ToListAsync(ct);

        return entries.Select(ToDto).ToList();
    }

    // ── Payment intents ───────────────────────────────────────────────────

    public async Task<PagedResult<AdminPaymentIntentDto>> ListPaymentIntentsAsync(AdminPaymentIntentFilter filter, CancellationToken ct = default)
    {
        var q = db.PaymentIntents.AsNoTracking().AsQueryable();

        if (filter.MerchantId is { } merchantId) q = q.Where(i => i.MerchantId == merchantId);
        if (!string.IsNullOrWhiteSpace(filter.Status)) q = q.Where(i => i.Status == filter.Status);
        if (!string.IsNullOrWhiteSpace(filter.Currency)) q = q.Where(i => i.Currency == filter.Currency);
        if (filter.FromUtc is { } from) q = q.Where(i => i.CreatedAtUtc >= from);
        if (filter.ToUtc is { } to) q = q.Where(i => i.CreatedAtUtc <= to);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var s = filter.Search.Trim();
            q = q.Where(i => i.MerchantOrderId == s || i.OrderReference == s || i.IdempotencyKey == s);
        }

        return await PageAsync(q.OrderByDescending(i => i.CreatedAtUtc), filter.Paging, ToDto, ct);
    }

    public async Task<AdminPaymentIntentDto?> GetPaymentIntentAsync(Guid id, CancellationToken ct = default)
    {
        var i = await db.PaymentIntents.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return i is null ? null : ToDto(i);
    }

    public async Task<IReadOnlyList<AdminTransactionDto>?> GetPaymentIntentTransactionsAsync(Guid intentId, CancellationToken ct = default)
    {
        var exists = await db.PaymentIntents.AsNoTracking().AnyAsync(i => i.Id == intentId, ct);
        if (!exists) return null;

        var txs = await db.Transactions.AsNoTracking()
            .Where(t => t.PaymentIntentId == intentId)
            .OrderBy(t => t.CreatedAtUtc)
            .ToListAsync(ct);

        return txs.Select(ToDto).ToList();
    }

    // ── Payouts ───────────────────────────────────────────────────────────

    public async Task<PagedResult<AdminPayoutDto>> ListPayoutsAsync(AdminPayoutFilter filter, CancellationToken ct = default)
    {
        var q = db.Payouts.AsNoTracking().AsQueryable();

        if (filter.MerchantId is { } merchantId) q = q.Where(p => p.MerchantId == merchantId);
        if (!string.IsNullOrWhiteSpace(filter.Status)) q = q.Where(p => p.Status == filter.Status);
        if (!string.IsNullOrWhiteSpace(filter.Currency)) q = q.Where(p => p.Currency == filter.Currency);
        if (filter.FromUtc is { } from) q = q.Where(p => p.CreatedAtUtc >= from);
        if (filter.ToUtc is { } to) q = q.Where(p => p.CreatedAtUtc <= to);

        return await PageAsync(q.OrderByDescending(p => p.CreatedAtUtc), filter.Paging, ToDto, ct);
    }

    public async Task<AdminPayoutDto?> GetPayoutAsync(Guid id, CancellationToken ct = default)
    {
        var p = await db.Payouts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return p is null ? null : ToDto(p);
    }

    // ── Settlements ───────────────────────────────────────────────────────

    public async Task<PagedResult<AdminSettlementBatchDto>> ListSettlementsAsync(AdminSettlementFilter filter, CancellationToken ct = default)
    {
        var q = db.SettlementBatches.AsNoTracking().AsQueryable();

        if (filter.MerchantId is { } merchantId) q = q.Where(b => b.MerchantId == merchantId);
        if (!string.IsNullOrWhiteSpace(filter.Currency)) q = q.Where(b => b.Currency == filter.Currency);
        if (!string.IsNullOrWhiteSpace(filter.Status) && Enum.TryParse<SettlementBatchStatus>(filter.Status, true, out var status))
        {
            q = q.Where(b => b.Status == status);
        }

        return await PageAsync(q.OrderByDescending(b => b.CreatedAtUtc), filter.Paging, ToDto, ct);
    }

    public async Task<AdminSettlementBatchDto?> GetSettlementAsync(Guid id, CancellationToken ct = default)
    {
        var b = await db.SettlementBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return b is null ? null : ToDto(b);
    }

    public async Task<IReadOnlyList<AdminSettlementItemDto>?> GetSettlementItemsAsync(Guid settlementId, CancellationToken ct = default)
    {
        var exists = await db.SettlementBatches.AsNoTracking().AnyAsync(b => b.Id == settlementId, ct);
        if (!exists) return null;

        var items = await db.SettlementBatchItems.AsNoTracking()
            .Where(i => i.SettlementBatchId == settlementId)
            .OrderBy(i => i.CreatedAtUtc)
            .ToListAsync(ct);

        return items.Select(ToDto).ToList();
    }

    // ── Ledger ────────────────────────────────────────────────────────────

    public async Task<PagedResult<AdminLedgerEntryDto>> ListLedgerEntriesAsync(AdminLedgerEntryFilter filter, CancellationToken ct = default)
    {
        var q = db.LedgerEntries.AsNoTracking().AsQueryable();

        if (filter.AccountId is { } accountId) q = q.Where(e => e.AccountId == accountId);
        if (filter.TransactionId is { } transactionId) q = q.Where(e => e.TransactionId == transactionId);
        if (!string.IsNullOrWhiteSpace(filter.Currency)) q = q.Where(e => e.Currency == filter.Currency);
        if (filter.FromUtc is { } from) q = q.Where(e => e.CreatedAtUtc >= from);
        if (filter.ToUtc is { } to) q = q.Where(e => e.CreatedAtUtc <= to);

        return await PageAsync(q.OrderByDescending(e => e.CreatedAtUtc), filter.Paging, ToDto, ct);
    }

    // ── Reconciliation ────────────────────────────────────────────────────

    public async Task<PagedResult<AdminReconciliationRunDto>> ListReconciliationRunsAsync(string? status, AdminPageRequest? paging, CancellationToken ct = default)
    {
        var q = db.ReconciliationStatements.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(s => s.Status == status);

        return await PageAsync(q.OrderByDescending(s => s.CreatedAtUtc), paging, ToDto, ct);
    }

    public async Task<AdminReconciliationRunDto?> GetReconciliationRunAsync(Guid id, CancellationToken ct = default)
    {
        var s = await db.ReconciliationStatements.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return s is null ? null : ToDto(s);
    }

    public async Task<PagedResult<AdminReconciliationExceptionDto>> ListReconciliationExceptionsAsync(AdminReconciliationExceptionFilter filter, CancellationToken ct = default)
    {
        // An exception is any reconciliation item that carries an exception status.
        var q = db.ReconciliationItems.AsNoTracking().Where(i => i.ExceptionStatus != null);

        if (!string.IsNullOrWhiteSpace(filter.ProviderCode)) q = q.Where(i => i.ProviderCode == filter.ProviderCode);
        if (!string.IsNullOrWhiteSpace(filter.Status)) q = q.Where(i => i.ExceptionStatus == filter.Status);

        return await PageAsync(q.OrderByDescending(i => i.CreatedAtUtc), filter.Paging, ToDto, ct);
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    /// <summary>
    /// Pages an entity query, then maps the page to DTOs in memory. Mapping after
    /// paging avoids translating enum-to-string conversions into SQL.
    /// </summary>
    private static async Task<PagedResult<TDto>> PageAsync<TEntity, TDto>(
        IQueryable<TEntity> query,
        AdminPageRequest? paging,
        Func<TEntity, TDto> map,
        CancellationToken ct)
    {
        var (page, pageSize) = Normalize(paging);
        var total = await query.CountAsync(ct);
        var rows = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)pageSize);
        return new PagedResult<TDto>(page, pageSize, total, totalPages, rows.Select(map).ToList());
    }

    internal static (int Page, int PageSize) Normalize(AdminPageRequest? paging)
    {
        var page = paging?.Page ?? 1;
        var size = paging?.PageSize ?? DefaultPageSize;
        if (page < 1) page = 1;
        if (size < 1) size = DefaultPageSize;
        if (size > MaxPageSize) size = MaxPageSize;
        return (page, size);
    }

    private static AdminTransactionDto ToDto(Transaction t) => new(
        t.Id, t.MerchantId, t.PaymentIntentId, t.PaymentAttemptId, t.Type, t.Status,
        t.Amount, t.Currency, t.AmountRefunded, t.FeeAmount, t.TaxAmount, t.SettledToLedger,
        t.ProviderReference, t.FailureCode, t.FailureMessage, t.CreatedAtUtc, t.CapturedAt);

    private static AdminPaymentIntentDto ToDto(PaymentIntent i) => new(
        i.Id, i.MerchantId, i.Amount, i.Currency, i.Status, i.MerchantOrderId,
        i.OrderReference, i.PreferredProvider, i.ExpiresAt, i.CreatedAtUtc);

    private static AdminPaymentAttemptDto ToDto(PaymentAttempt a) => new(
        a.Id, a.PaymentIntentId, a.AttemptNumber, a.ProviderCode, a.Status, a.Amount,
        a.Currency, a.ProviderReference, a.ProviderTransactionId, a.FailureCode,
        a.FailureMessage, a.StartedAt, a.CompletedAt);

    private static AdminLedgerEntryDto ToDto(LedgerEntry e) => new(
        e.Id, e.AccountId, e.TransactionId, e.Amount, e.Currency, e.EntryType, e.Description, e.CreatedAtUtc);

    private static AdminPayoutDto ToDto(Payout p) => new(
        p.Id, p.MerchantId, p.Amount, p.Currency, p.Status, p.DestinationType, p.DestinationRef,
        p.ProviderReference, p.FailureReason, p.RequiresComplianceHold, p.CreatedAtUtc);

    private static AdminSettlementBatchDto ToDto(SettlementBatch b) => new(
        b.Id, b.MerchantId, b.BatchReference, b.PeriodStartUtc, b.PeriodEndUtc,
        b.GrossAmountMinorUnits, b.FeeAmountMinorUnits, b.NetAmountMinorUnits, b.Currency,
        b.Status.ToString(), b.ItemCount, b.CreatedAtUtc);

    private static AdminSettlementItemDto ToDto(SettlementBatchItem i) => new(
        i.Id, i.SettlementBatchId, i.PaymentAttemptId, i.AmountMinorUnits, i.FeeAmountMinorUnits, i.Currency);

    private static AdminReconciliationRunDto ToDto(ReconciliationStatement s) => new(
        s.Id, s.ProviderCode, s.MerchantId, s.Currency, s.StatementDate, s.PeriodStart, s.PeriodEnd,
        s.TotalAmountClaimed, s.TotalFeesClaimed, s.TotalLineItems, s.Status, s.CreatedAtUtc);

    private static AdminReconciliationExceptionDto ToDto(ReconciliationItem i) => new(
        i.Id, i.StatementId, i.ProviderCode, i.MerchantId, i.ProviderTransactionId, i.ProviderReference,
        i.ProviderAmount, i.InternalAmount, i.AmountDiscrepancy, i.MatchStatus, i.ExceptionStatus,
        i.DiscrepancyReason, i.MatchedTransactionId, i.CreatedAtUtc);
}
