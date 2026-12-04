using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;

namespace AllTech.Payments.Implementation.Services;

public class LedgerService : ILedgerService
{
    public const string SandboxDemoCurrency = "ETB";
    public const long SandboxDemoBalanceMinorUnits = 5_000_000L; // 50,000.00 ETB
    public const string SandboxDemoDescription = "Sandbox demo balance";

    private readonly IEnvironmentContext? _environmentContext;
    private readonly PaymentDbContext _dbContext;
    private readonly IFeeCalculatorService _feeCalculator;
    private readonly ILogger<LedgerService> _logger;

    public LedgerService(
        PaymentDbContext dbContext,
        IFeeCalculatorService feeCalculator,
        ILogger<LedgerService> logger,
        IEnvironmentContext? environmentContext = null)
    {
        _dbContext = dbContext;
        _feeCalculator = feeCalculator;
        _logger = logger;
        _environmentContext = environmentContext;
    }

    private bool CurrentIsSandbox => _environmentContext?.IsSandbox == true;

    public async Task<Transaction> SettlePaymentToLedgerAsync(
        Guid paymentIntentId,
        Guid? paymentAttemptId = null,
        CancellationToken cancellationToken = default)
    {
        var intent = await _dbContext.PaymentIntents
            .FirstOrDefaultAsync(i => i.Id == paymentIntentId, cancellationToken);

        if (intent == null)
            throw new DomainException(StatusCodes.Status404NotFound, "intent.not_found", "Payment intent not found for ledger settlement.");

        // Idempotency: Check if already settled
        var existingTx = await _dbContext.Transactions
            .FirstOrDefaultAsync(t => t.PaymentIntentId == paymentIntentId && t.SettledToLedger, cancellationToken);

        if (existingTx != null)
        {
            _logger.LogInformation("PaymentIntent {IntentId} already settled to ledger via Transaction {TxId}", paymentIntentId, existingTx.Id);
            return existingTx;
        }

        var providerCode = ExtractPreferredProvider(intent.Metadata);
        var fee = await _feeCalculator.CalculateFeeAsync(intent.MerchantId, intent.Amount, providerCode, intent.Currency, cancellationToken);

        var isSandbox = intent.IsSandbox;
        var merchantAccount = await GetOrCreateAccountAsync(intent.MerchantId, "merchant_balance", intent.Currency, "Merchant Settlement Account", isSandbox, cancellationToken);
        var platformFeeAccount = await GetOrCreateAccountAsync(null, "platform_fee", intent.Currency, "AllTech Platform Fee Income", isSandbox, cancellationToken);
        var clearingAccount = await GetOrCreateAccountAsync(null, "external_clearing", intent.Currency, $"Receivable Clearing ({providerCode})", isSandbox, cancellationToken);

        var transaction = CreateTransactionRecord(intent, paymentAttemptId, fee.FeeAmount);
        _dbContext.Transactions.Add(transaction);

        CreateAndAddBalancedEntries(transaction.Id, intent, fee, clearingAccount.Id, merchantAccount.Id, platformFeeAccount.Id);

        await _dbContext.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Settled PaymentIntent {IntentId} to ledger: Gross {Gross}, Net {Net}, Fee {Fee}", intent.Id, fee.GrossAmount, fee.NetAmount, fee.FeeAmount);

        return transaction;
    }

    public async Task<Transaction> SettleRefundToLedgerAsync(
        Guid paymentIntentId,
        long refundAmount,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        var intent = await _dbContext.PaymentIntents
            .FirstOrDefaultAsync(i => i.Id == paymentIntentId, cancellationToken);

        if (intent == null)
            throw new DomainException(StatusCodes.Status404NotFound, "intent.not_found", "Payment intent not found for refund settlement.");

        var providerCode = ExtractPreferredProvider(intent.Metadata);
        var isSandbox = intent.IsSandbox;
        var merchantAccount = await GetOrCreateAccountAsync(intent.MerchantId, "merchant_balance", intent.Currency, "Merchant Settlement Account", isSandbox, cancellationToken);
        var clearingAccount = await GetOrCreateAccountAsync(null, "external_clearing", intent.Currency, $"Receivable Clearing ({providerCode})", isSandbox, cancellationToken);

        var refundTx = new Transaction
        {
            IsSandbox = isSandbox,
            MerchantId = intent.MerchantId,
            PaymentIntentId = intent.Id,
            Type = "refund",
            Status = "succeeded",
            Amount = refundAmount,
            Currency = intent.Currency,
            SettledToLedger = true,
            ReversedAt = DateTime.UtcNow,
            Description = reason ?? $"Refund for {intent.MerchantOrderId ?? intent.Id.ToString()}",
            CapturedAt = DateTime.UtcNow
        };
        _dbContext.Transactions.Add(refundTx);

        _dbContext.LedgerEntries.Add(new LedgerEntry
        {
            IsSandbox = isSandbox,
            AccountId = merchantAccount.Id,
            TransactionId = refundTx.Id,
            Amount = refundAmount,
            Currency = intent.Currency,
            EntryType = "debit",
            Description = $"Debit merchant balance for refund {intent.MerchantOrderId}"
        });

        _dbContext.LedgerEntries.Add(new LedgerEntry
        {
            IsSandbox = isSandbox,
            AccountId = clearingAccount.Id,
            TransactionId = refundTx.Id,
            Amount = refundAmount,
            Currency = intent.Currency,
            EntryType = "credit",
            Description = $"Credit clearing account for refund return {intent.MerchantOrderId}"
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Settled refund of {Amount} {Currency} for intent {IntentId} to ledger", refundAmount, intent.Currency, intent.Id);

        return refundTx;
    }

    public async Task<Transaction> SettlePayoutToLedgerAsync(
        Payout payout,
        CancellationToken cancellationToken = default)
    {
        if (payout == null)
            throw new ArgumentNullException(nameof(payout));

        var isSandbox = payout.IsSandbox;
        var merchantAccount = await GetOrCreateAccountAsync(
            payout.MerchantId,
            "merchant_balance",
            payout.Currency,
            "Merchant Settlement Account",
            isSandbox,
            cancellationToken);

        var payoutClearingAccount = await GetOrCreateAccountAsync(
            null,
            "payout_clearing",
            payout.Currency,
            "External Payout Clearing Account",
            isSandbox,
            cancellationToken);

        var reference = payout.BankFileReference ?? payout.Id.ToString()[..8].ToUpperInvariant();
        var payoutTx = new Transaction
        {
            IsSandbox = isSandbox,
            MerchantId = payout.MerchantId,
            Type = "payout",
            Status = "succeeded",
            Amount = payout.Amount,
            Currency = payout.Currency,
            SettledToLedger = true,
            AuthorizedAt = DateTime.UtcNow,
            CapturedAt = DateTime.UtcNow,
            Description = $"Payout disbursement {reference} to {payout.DestinationType}:{payout.DestinationRef}"
        };
        _dbContext.Transactions.Add(payoutTx);

        _dbContext.LedgerEntries.Add(new LedgerEntry
        {
            IsSandbox = isSandbox,
            AccountId = merchantAccount.Id,
            TransactionId = payoutTx.Id,
            Amount = payout.Amount,
            Currency = payout.Currency,
            EntryType = "debit",
            Description = $"Debit merchant balance for payout {reference}"
        });

        _dbContext.LedgerEntries.Add(new LedgerEntry
        {
            IsSandbox = isSandbox,
            AccountId = payoutClearingAccount.Id,
            TransactionId = payoutTx.Id,
            Amount = payout.Amount,
            Currency = payout.Currency,
            EntryType = "credit",
            Description = $"Credit payout clearing for disbursement {reference}"
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        _logger.LogInformation(
            "Settled payout {PayoutId} ({Amount} {Currency}) to ledger for merchant {MerchantId}",
            payout.Id, payout.Amount, payout.Currency, payout.MerchantId);

        return payoutTx;
    }

    public async Task<MerchantLedgerBalanceDto> GetMerchantBalanceAsync(
        Guid merchantId,
        string currency = "ETB",
        CancellationToken cancellationToken = default)
    {
        var isSandbox = CurrentIsSandbox;
        var account = await _dbContext.LedgerAccounts
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.MerchantId == merchantId && a.Type == "merchant_balance" && a.Currency == currency && a.IsSandbox == isSandbox, cancellationToken);

        if (account == null && isSandbox && currency == SandboxDemoCurrency)
        {
            // First sandbox read for this merchant: open the demo ledger with test funds.
            account = await SeedSandboxDemoBalanceAsync(merchantId, currency, cancellationToken);
        }

        if (account == null)
        {
            return new MerchantLedgerBalanceDto(merchantId, 0, 0, 0, currency, 0);
        }

        var entries = await _dbContext.LedgerEntries
            .AsNoTracking()
            .Where(e => e.AccountId == account.Id)
            .ToListAsync(cancellationToken);

        long totalCredits = entries.Where(e => e.EntryType == "credit").Sum(e => e.Amount);
        long totalDebits = entries.Where(e => e.EntryType == "debit").Sum(e => e.Amount);
        long availableBalance = totalCredits - totalDebits;

        int totalTx = await _dbContext.Transactions
            .AsNoTracking()
            .CountAsync(t => t.MerchantId == merchantId && t.SettledToLedger && t.IsSandbox == isSandbox, cancellationToken);

        return new MerchantLedgerBalanceDto(merchantId, totalCredits, totalDebits, availableBalance, currency, totalTx);
    }

    public async Task<IReadOnlyList<LedgerEntrySummaryDto>> GetMerchantEntriesAsync(
        Guid merchantId,
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var isSandbox = CurrentIsSandbox;
        var accountIds = await _dbContext.LedgerAccounts
            .AsNoTracking()
            .Where(a => a.MerchantId == merchantId && a.IsSandbox == isSandbox)
            .Select(a => a.Id)
            .ToListAsync(cancellationToken);

        if (accountIds.Count == 0) return [];

        var entries = await _dbContext.LedgerEntries
            .AsNoTracking()
            .Where(e => accountIds.Contains(e.AccountId))
            .OrderByDescending(e => e.CreatedAtUtc)
            .Take(Math.Clamp(limit, 1, 200))
            .Select(e => new LedgerEntrySummaryDto(
                e.Id,
                e.AccountId,
                "merchant_balance",
                e.TransactionId,
                e.Amount,
                e.Currency,
                e.EntryType ?? "credit",
                e.Description,
                e.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return entries;
    }

    /// <summary>
    /// Opens a sandbox merchant balance with the demo amount. Sandbox only; the
    /// live ledger is never seeded. Amounts are minor units (50,000.00 ETB).
    /// </summary>
    private async Task<LedgerAccount> SeedSandboxDemoBalanceAsync(
        Guid merchantId,
        string currency,
        CancellationToken cancellationToken)
    {
        var account = await GetOrCreateAccountAsync(
            merchantId, "merchant_balance", currency, "Sandbox merchant balance", true, cancellationToken);

        var hasOpening = await _dbContext.LedgerEntries
            .AnyAsync(e => e.AccountId == account.Id && e.Description == SandboxDemoDescription, cancellationToken);

        if (!hasOpening)
        {
            _dbContext.LedgerEntries.Add(new LedgerEntry
            {
                AccountId = account.Id,
                IsSandbox = true,
                Amount = SandboxDemoBalanceMinorUnits,
                Currency = currency,
                EntryType = "credit",
                Description = SandboxDemoDescription
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return account;
    }

    private async Task<LedgerAccount> GetOrCreateAccountAsync(
        Guid? merchantId,
        string type,
        string currency,
        string name,
        bool isSandbox,
        CancellationToken cancellationToken)
    {
        var account = await _dbContext.LedgerAccounts
            .FirstOrDefaultAsync(a => a.MerchantId == merchantId && a.Type == type && a.Currency == currency && a.IsSandbox == isSandbox, cancellationToken);

        if (account != null) return account;

        account = new LedgerAccount
        {
            IsSandbox = isSandbox,
            MerchantId = merchantId,
            Type = type,
            Currency = currency,
            Name = name
        };

        _dbContext.LedgerAccounts.Add(account);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return account;
    }

    private static Transaction CreateTransactionRecord(PaymentIntent intent, Guid? attemptId, long feeAmount)
    {
        return new Transaction
        {
            IsSandbox = intent.IsSandbox,
            MerchantId = intent.MerchantId,
            PaymentIntentId = intent.Id,
            PaymentAttemptId = attemptId,
            CustomerId = intent.CustomerId,
            Type = "charge",
            Status = "succeeded",
            Amount = intent.Amount,
            Currency = intent.Currency,
            FeeAmount = feeAmount,
            SettledToLedger = true,
            AuthorizedAt = DateTime.UtcNow,
            CapturedAt = DateTime.UtcNow,
            Description = $"Charge settlement for order {intent.MerchantOrderId ?? intent.Id.ToString()[..8].ToUpperInvariant()}"
        };
    }

    private void CreateAndAddBalancedEntries(
        Guid transactionId,
        PaymentIntent intent,
        FeeCalculationResult fee,
        Guid clearingAccountId,
        Guid merchantAccountId,
        Guid platformFeeAccountId)
    {
        // Double-entry validation: Gross Debit == Net Credit + Fee Credit
        long totalDebit = fee.GrossAmount;
        long totalCredit = fee.NetAmount + fee.FeeAmount;

        if (totalDebit != totalCredit)
        {
            throw new InvalidOperationException($"Double-entry imbalance detected: Debit ({totalDebit}) != Credit ({totalCredit})");
        }

        var orderRef = intent.MerchantOrderId ?? intent.Id.ToString()[..8].ToUpperInvariant();

        // 1. External Clearing Debit (Receivable from provider)
        _dbContext.LedgerEntries.Add(new LedgerEntry
        {
            IsSandbox = intent.IsSandbox,
            AccountId = clearingAccountId,
            TransactionId = transactionId,
            Amount = fee.GrossAmount,
            Currency = intent.Currency,
            EntryType = "debit",
            Description = $"Gross clearing receivable for order {orderRef}"
        });

        // 2. Merchant Balance Credit (Net payable to merchant)
        _dbContext.LedgerEntries.Add(new LedgerEntry
        {
            IsSandbox = intent.IsSandbox,
            AccountId = merchantAccountId,
            TransactionId = transactionId,
            Amount = fee.NetAmount,
            Currency = intent.Currency,
            EntryType = "credit",
            Description = $"Net settlement credit for order {orderRef}"
        });

        // 3. Platform Fee Credit (AllTech fee revenue)
        _dbContext.LedgerEntries.Add(new LedgerEntry
        {
            IsSandbox = intent.IsSandbox,
            AccountId = platformFeeAccountId,
            TransactionId = transactionId,
            Amount = fee.FeeAmount,
            Currency = intent.Currency,
            EntryType = "credit",
            Description = $"Platform fee ({fee.FeePlanName}) for order {orderRef}"
        });
    }

    private static string ExtractPreferredProvider(string? metadata)
    {
        if (string.IsNullOrWhiteSpace(metadata) || metadata == "{}") return "GENERIC";
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(metadata);
            if (doc.RootElement.TryGetProperty("PreferredProvider", out var p) && !string.IsNullOrWhiteSpace(p.GetString()))
            {
                return p.GetString()!;
            }
        }
        catch { }
        return "GENERIC";
    }
}
