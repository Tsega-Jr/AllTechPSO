using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Enums.Providers;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Exceptions;

namespace AllTech.Payments.Implementation.Services.Admin;

public sealed class AdminPaymentCommandService(
    PaymentDbContext db,
    IRefundService refundService,
    IPayoutService payoutService,
    ISettlementService settlementService,
    IReconciliationService reconciliationService,
    IAdminPaymentQueryService queries,
    ILogger<AdminPaymentCommandService> logger,
    IOutboxService outbox) : IAdminPaymentCommandService
{
    public async Task<AdminRefundDto> ApproveRefundAsync(Guid id, AdminRefundDecisionRequest request, string? actor, CancellationToken ct = default)
    {
        var refund = await RequireRefund(id, ct);
        if (refund.Status is "succeeded" or "captured")
            return await queries.GetRefundAsync(id, ct);

        if (refund.Status is "rejected" or "failed" or "canceled")
            throw Conflict("refund.not_approvable", $"Refund is '{refund.Status}' and cannot be approved.");

        await WithTransactionAsync(async () =>
        {
            // Validate under the payment's row lock, so two approvals of refunds on the same
            // payment can't both pass the balance check.
            if (refund.PaymentIntentId is Guid lockedIntentId)
                await PaymentDbTransactions.LockIntentAsync(db, lockedIntentId, ct);
            await ValidateRefundableAsync(refund, ct);

            if (!refund.SettledToLedger && refund.PaymentIntentId is Guid intentId)
                await PostRefundEntriesOnExistingTransactionAsync(refund, intentId, request.Reason, ct);

            refund.Status = "succeeded";
            refund.SettledToLedger = true;
            refund.Description = AppendActor(refund.Description, "approved", actor, request.Reason, request.ApprovalReference);
            refund.UpdatedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }, ct);

        logger.LogInformation("Refund {RefundId} approved by {Actor} approval={Approval}", id, actor, request.ApprovalReference);
        await NotifyRefundCompletedAsync(refund, ct);
        return await queries.GetRefundAsync(id, ct);
    }

    public async Task<AdminRefundDto> RejectRefundAsync(Guid id, AdminRefundDecisionRequest request, string? actor, CancellationToken ct = default)
    {
        var refund = await RequireRefund(id, ct);
        if (refund.Status is "succeeded" or "captured")
            throw Conflict("refund.already_processed", "A posted refund cannot be rejected. Use a reversing refund if a correction is required.");
        if (refund.SettledToLedger)
            throw Conflict("refund.already_posted", "Refund ledger entries have already been posted.");

        refund.Status = "rejected";
        refund.FailureMessage = request.Reason ?? "Rejected by administrator";
        refund.Description = AppendActor(refund.Description, "rejected", actor, request.Reason, request.ApprovalReference);
        refund.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Refund {RefundId} rejected by {Actor}", id, actor);
        return await queries.GetRefundAsync(id, ct);
    }

    public async Task<AdminRefundDto> HoldRefundAsync(Guid id, AdminRefundDecisionRequest request, string? actor, CancellationToken ct = default)
    {
        var refund = await RequireRefund(id, ct);
        if (refund.Status is "succeeded" or "captured")
            throw Conflict("refund.already_processed", "A posted refund cannot be held.");
        if (refund.Status == "held")
            return await queries.GetRefundAsync(id, ct);

        refund.Status = "held";
        refund.Description = AppendActor(refund.Description, "held", actor, request.Reason, request.ApprovalReference);
        refund.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Refund {RefundId} held by {Actor}", id, actor);
        return await queries.GetRefundAsync(id, ct);
    }

    public async Task<AdminPayoutDto> HoldPayoutAsync(Guid id, AdminPayoutHoldRequest request, string? actor, CancellationToken ct = default)
    {
        var payout = await RequirePayout(id, ct);
        if (payout.Status == "paid")
            throw Conflict("payout.already_paid", "A disbursed payout cannot be held.");
        if (payout.Status == "canceled")
            throw Conflict("payout.canceled", "A canceled payout cannot be held.");

        payout.RequiresComplianceHold = true;
        if (payout.Status is "pending" or "pending_approval")
            payout.Status = "pending_approval";
        payout.FailureReason = request.Reason ?? payout.FailureReason;
        payout.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Payout {PayoutId} held by {Actor}: {Reason}", id, actor, request.Reason);
        return await queries.GetPayoutAsync(id, ct);
    }

    public async Task<AdminPayoutDto> ReleasePayoutAsync(Guid id, AdminReasonRequest request, string? actor, CancellationToken ct = default)
    {
        var payout = await RequirePayout(id, ct);
        if (payout.Status == "paid")
            throw Conflict("payout.already_paid", "A disbursed payout cannot be released from hold.");
        if (!payout.RequiresComplianceHold && payout.Status != "pending_approval")
            return await queries.GetPayoutAsync(id, ct);

        payout.RequiresComplianceHold = false;
        if (payout.Status == "pending_approval")
            payout.Status = "pending";
        payout.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Payout {PayoutId} released by {Actor}", id, actor);
        return await queries.GetPayoutAsync(id, ct);
    }

    public async Task<AdminPayoutDto> ApprovePayoutAsync(Guid id, AdminReasonRequest request, string? actor, CancellationToken ct = default)
    {
        await payoutService.ApprovePayoutAsync(id, actor, ct);
        logger.LogInformation("Payout {PayoutId} approved by {Actor} approval={Approval}", id, actor, request.ApprovalReference);
        return await queries.GetPayoutAsync(id, ct);
    }

    public async Task<AdminPayoutDto> RejectPayoutAsync(Guid id, AdminReasonRequest request, string? actor, CancellationToken ct = default)
    {
        await payoutService.CancelPayoutAsync(id, request.Reason ?? "Rejected by administrator", ct);
        logger.LogInformation("Payout {PayoutId} rejected by {Actor}", id, actor);
        return await queries.GetPayoutAsync(id, ct);
    }

    public async Task<AdminPayoutDto> RetryPayoutAsync(Guid id, AdminPayoutRetryRequest request, string? actor, CancellationToken ct = default)
    {
        var payout = await RequirePayout(id, ct);
        if (payout.Status == "paid")
            throw Conflict("payout.already_paid", "Cannot retry a payout that has already been disbursed.");
        if (payout.Status is "in_transit" or "unknown")
            throw Conflict("payout.unknown_outcome", "Provider outcome is unknown. Inquire status before retrying.");
        if (payout.Status is not ("failed" or "pending" or "pending_approval"))
            throw Conflict("payout.invalid_status", $"Payout is in '{payout.Status}' state and cannot be retried.");

        payout.Status = payout.RequiresComplianceHold ? "pending_approval" : "pending";
        payout.FailureReason = request.Reason;
        payout.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        if (!payout.RequiresComplianceHold)
            await payoutService.ApprovePayoutAsync(id, actor, ct);

        logger.LogInformation("Payout {PayoutId} retried by {Actor}", id, actor);
        return await queries.GetPayoutAsync(id, ct);
    }

    public async Task<AdminPayoutDto> InquirePayoutStatusAsync(Guid id, CancellationToken ct = default)
    {
        var payout = await RequirePayout(id, ct);
        if (payout.Status is "in_transit" or "unknown")
        {
            logger.LogInformation("Payout {PayoutId} inquiry left status {Status}; no provider payout adapter is registered.", id, payout.Status);
            return await queries.GetPayoutAsync(id, ct);
        }

        return await queries.GetPayoutAsync(id, ct);
    }

    public async Task<AdminSettlementDto> RecalculateSettlementAsync(Guid id, AdminSettlementRecalculationRequest request, string? actor, CancellationToken ct = default)
    {
        var batch = await db.SettlementBatches.FirstOrDefaultAsync(b => b.Id == id, ct)
                    ?? throw NotFound("settlement.not_found", "Settlement was not found.");
        if (batch.Status is SettlementBatchStatus.PaidOut)
            throw Conflict("settlement.already_paid", "Paid settlements cannot be recalculated.");

        var calc = await settlementService.CalculateSettlementAsync(
            new SettlementCalculationRequestDto(batch.MerchantId, request.CutoffTimeUtc ?? batch.PeriodEndUtc, request.Currency ?? batch.Currency),
            ct);

        batch.GrossAmountMinorUnits = calc.GrossSettledVolume;
        batch.FeeAmountMinorUnits = calc.PlatformFees;
        batch.NetAmountMinorUnits = calc.SettleableBalance;
        batch.ItemCount = calc.SettledTransactionCount;
        batch.Status = SettlementBatchStatus.Calculated;
        batch.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Settlement {SettlementId} recalculated by {Actor} without additional ledger postings", id, actor);
        return await queries.GetSettlementAsync(id, ct);
    }

    public async Task<AdminSettlementDto> HoldSettlementAsync(Guid id, AdminReasonRequest request, string? actor, CancellationToken ct = default)
    {
        var batch = await db.SettlementBatches.FirstOrDefaultAsync(b => b.Id == id, ct)
                    ?? throw NotFound("settlement.not_found", "Settlement was not found.");
        if (batch.Status == SettlementBatchStatus.PaidOut)
            throw Conflict("settlement.already_paid", "Paid settlements cannot be held.");
        batch.Status = SettlementBatchStatus.Pending;
        batch.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Settlement {SettlementId} held by {Actor}: {Reason}", id, actor, request.Reason);
        return await queries.GetSettlementAsync(id, ct);
    }

    public async Task<AdminSettlementDto> ApproveSettlementAsync(Guid id, AdminReasonRequest request, string? actor, CancellationToken ct = default)
    {
        var batch = await db.SettlementBatches.FirstOrDefaultAsync(b => b.Id == id, ct)
                    ?? throw NotFound("settlement.not_found", "Settlement was not found.");
        if (batch.Status == SettlementBatchStatus.Approved)
            return await queries.GetSettlementAsync(id, ct);
        if (batch.Status == SettlementBatchStatus.PaidOut)
            throw Conflict("settlement.already_paid", "Settlement is already paid out.");
        if (batch.Status is not (SettlementBatchStatus.Calculated or SettlementBatchStatus.Pending))
            throw Conflict("settlement.invalid_status", $"Settlement is in '{batch.Status}' state and cannot be approved.");

        batch.Status = SettlementBatchStatus.Approved;
        batch.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Settlement {SettlementId} approved by {Actor} approval={Approval}", id, actor, request.ApprovalReference);
        return await queries.GetSettlementAsync(id, ct);
    }

    public async Task<AdminLedgerEntryDto> PostLedgerAdjustmentAsync(AdminLedgerAdjustmentRequest request, string? actor, CancellationToken ct = default)
    {
        if (request.Amount <= 0)
            throw BadRequest("ledger.invalid_amount", "Adjustment amount must be greater than zero.");
        if (request.DebitAccountId == request.CreditAccountId)
            throw BadRequest("ledger.same_account", "Debit and credit accounts must be different.");
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw BadRequest("ledger.reason_required", "Adjustment reason is required.");

        if (!string.IsNullOrWhiteSpace(request.IdempotencyKey))
        {
            var existing = await db.Transactions.AsNoTracking()
                .FirstOrDefaultAsync(t => t.Type == "adjustment" && t.IdempotencyKey == request.IdempotencyKey, ct);
            if (existing != null)
            {
                var existingEntries = await queries.GetLedgerEntriesForTransactionAsync(existing.Id, ct);
                return existingEntries.FirstOrDefault(e => e.EntryType == "debit")
                       ?? throw Conflict("ledger.adjustment_exists", "Idempotent adjustment already posted.");
            }
        }

        var debit = await db.LedgerAccounts.FirstOrDefaultAsync(a => a.Id == request.DebitAccountId, ct)
                    ?? throw NotFound("ledger.account_not_found", "Debit account was not found.");
        var credit = await db.LedgerAccounts.FirstOrDefaultAsync(a => a.Id == request.CreditAccountId, ct)
                     ?? throw NotFound("ledger.account_not_found", "Credit account was not found.");
        var currency = string.IsNullOrWhiteSpace(request.Currency) ? debit.Currency : request.Currency.ToUpperInvariant();
        if (!string.Equals(debit.Currency, currency, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(credit.Currency, currency, StringComparison.OrdinalIgnoreCase))
            throw BadRequest("ledger.currency_mismatch", "Adjustment currency must match both accounts.");

        Guid adjustmentId = Guid.Empty;
        await WithTransactionAsync(async () =>
        {
            var adjustment = new Transaction
            {
                MerchantId = request.MerchantId ?? debit.MerchantId ?? credit.MerchantId ?? Guid.Empty,
                Type = "adjustment",
                Status = "succeeded",
                Amount = request.Amount,
                Currency = currency,
                SettledToLedger = true,
                IdempotencyKey = request.IdempotencyKey,
                Description = AppendActor(request.Reason, "adjustment", actor, request.Reason, request.ApprovalReference),
                CapturedAt = DateTime.UtcNow
            };
            db.Transactions.Add(adjustment);
            db.LedgerEntries.Add(new LedgerEntry
            {
                AccountId = debit.Id,
                TransactionId = adjustment.Id,
                Amount = request.Amount,
                Currency = currency,
                EntryType = "debit",
                Description = $"Adjustment debit: {request.Reason}"
            });
            db.LedgerEntries.Add(new LedgerEntry
            {
                AccountId = credit.Id,
                TransactionId = adjustment.Id,
                Amount = request.Amount,
                Currency = currency,
                EntryType = "credit",
                Description = $"Adjustment credit: {request.Reason}"
            });
            await db.SaveChangesAsync(ct);
            adjustmentId = adjustment.Id;
        }, ct);

        logger.LogInformation("Ledger adjustment {TxId} posted by {Actor} debit={Debit} credit={Credit} amount={Amount}",
            adjustmentId, actor, debit.Id, credit.Id, request.Amount);

        var mapped = await queries.GetLedgerEntriesForTransactionAsync(adjustmentId, ct);
        return mapped.First(e => e.EntryType == "debit");
    }

    public async Task<AdminReconciliationRunDto> StartReconciliationRunAsync(AdminReconciliationRunRequest request, string? actor, CancellationToken ct = default)
    {
        if (request.LineItems is { Count: > 0 })
        {
            if (string.IsNullOrWhiteSpace(request.ProviderCode))
                throw BadRequest("recon.provider_required", "Provider code is required to ingest a statement.");
            var ingested = await reconciliationService.IngestStatementAsync(new IngestStatementRequestDto(
                request.ProviderCode,
                request.MerchantId,
                request.StatementDate ?? DateTime.UtcNow,
                request.PeriodStart ?? DateTime.UtcNow.Date,
                request.PeriodEnd ?? DateTime.UtcNow,
                string.IsNullOrWhiteSpace(request.Currency) ? "ETB" : request.Currency,
                request.SourceReference,
                request.LineItems), ct);
            await reconciliationService.RunMatchingAsync(ingested.Id, ct);
            logger.LogInformation("Reconciliation run {Id} ingested and matched by {Actor}", ingested.Id, actor);
            return await queries.GetReconciliationRunAsync(ingested.Id, ct);
        }

        var pending = db.ReconciliationStatements.Where(s => s.Status == "pending");
        if (!string.IsNullOrWhiteSpace(request.ProviderCode))
            pending = pending.Where(s => s.ProviderCode == request.ProviderCode);
        var statement = await pending.OrderByDescending(s => s.CreatedAtUtc).FirstOrDefaultAsync(ct)
                        ?? throw BadRequest("recon.no_pending_statement", "No pending statement exists. Supply line items to ingest a new run.");
        await reconciliationService.RunMatchingAsync(statement.Id, ct);
        logger.LogInformation("Reconciliation run {Id} matched by {Actor}", statement.Id, actor);
        return await queries.GetReconciliationRunAsync(statement.Id, ct);
    }

    public async Task<AdminReconciliationExceptionDto> ResolveReconciliationExceptionAsync(Guid id, AdminExceptionResolutionRequest request, string? actor, CancellationToken ct = default)
    {
        var updated = await reconciliationService.UpdateExceptionAsync(id, new UpdateExceptionRequestDto(
            "resolved",
            AppendActor(request.Notes, "resolved", actor, request.Resolution, request.ApprovalReference)), ct);
        return await queries.GetReconciliationExceptionAsync(updated.Id, ct);
    }

    public async Task<AdminFinancialExceptionDto> AssignFinancialExceptionAsync(Guid id, AdminExceptionAssignmentRequest request, string? actor, CancellationToken ct = default)
    {
        var item = await db.ReconciliationItems.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (item != null)
        {
            item.ExceptionStatus = string.IsNullOrWhiteSpace(item.ExceptionStatus) || item.ExceptionStatus == "open"
                ? "under_review"
                : item.ExceptionStatus;
            item.Notes = $"assignee:{request.Assignee}|{AppendActor(item.Notes, "assigned", actor, request.Reason, null)}";
            item.UpdatedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return await queries.GetFinancialExceptionAsync(id, ct);
        }

        var payout = await db.Payouts.FirstOrDefaultAsync(p => p.Id == id, ct)
                     ?? throw NotFound("exception.not_found", "Financial exception was not found.");
        payout.FailureReason = $"assignee:{request.Assignee}|{request.Reason}";
        payout.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return await queries.GetFinancialExceptionAsync(id, ct);
    }

    public async Task<AdminFinancialExceptionDto> ResolveFinancialExceptionAsync(Guid id, AdminExceptionResolutionRequest request, string? actor, CancellationToken ct = default)
    {
        var item = await db.ReconciliationItems.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (item != null)
        {
            await reconciliationService.UpdateExceptionAsync(id, new UpdateExceptionRequestDto(
                "resolved", AppendActor(request.Notes, "resolved", actor, request.Resolution, request.ApprovalReference)), ct);
            return await queries.GetFinancialExceptionAsync(id, ct);
        }

        throw NotFound("exception.not_found", "Only reconciliation exceptions can be resolved through this command. Payout exceptions must be held, released, or inquired.");
    }

    public async Task<AdminFinancialExceptionDto> EscalateFinancialExceptionAsync(Guid id, AdminExceptionResolutionRequest request, string? actor, CancellationToken ct = default)
    {
        var item = await db.ReconciliationItems.FirstOrDefaultAsync(i => i.Id == id, ct)
                   ?? throw NotFound("exception.not_found", "Financial exception was not found.");
        await reconciliationService.UpdateExceptionAsync(id, new UpdateExceptionRequestDto(
            "escalated", AppendActor(request.Notes, "escalated", actor, request.Resolution, request.ApprovalReference)), ct);
        return await queries.GetFinancialExceptionAsync(id, ct);
    }

    public async Task<AdminRoutingRuleDto> PublishRoutingRuleAsync(Guid id, AdminReasonRequest request, string? actor, CancellationToken ct = default)
    {
        var rule = await db.RoutingRules.FirstOrDefaultAsync(r => r.Id == id, ct)
                   ?? throw NotFound("routing.not_found", "Routing rule was not found.");
        rule.Status = "active";
        rule.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Routing rule {RuleId} published by {Actor} approval={Approval}", id, actor, request.ApprovalReference);
        return await queries.GetRoutingRuleAsync(id, ct);
    }

    public async Task<AdminProviderIntegrationDto> SetProviderAvailabilityAsync(Guid id, AdminProviderAvailabilityRequest request, string? actor, CancellationToken ct = default)
    {
        var integration = await db.ProviderIntegrations.FirstOrDefaultAsync(p => p.Id == id, ct)
                          ?? throw NotFound("provider.not_found", "Provider integration was not found.");
        if (!Enum.TryParse<IntegrationStatus>(request.Status, true, out var status))
            throw BadRequest("provider.invalid_status", "Availability status is not a valid IntegrationStatus.");
        integration.Status = status;
        integration.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Provider {ProviderId} availability set to {Status} by {Actor}", id, status, actor);
        return MapProvider(integration);
    }

    public async Task<AdminProviderIntegrationDto> SetProviderConfigurationAsync(Guid id, AdminProviderConfigurationRequest request, string? actor, CancellationToken ct = default)
    {
        var integration = await db.ProviderIntegrations.FirstOrDefaultAsync(p => p.Id == id, ct)
                          ?? throw NotFound("provider.not_found", "Provider integration was not found.");
        if (request.BaseUrl != null)
        {
            if (request.BaseUrl.Length > 0 && !Uri.TryCreate(request.BaseUrl, UriKind.Absolute, out _))
                throw BadRequest("provider.invalid_base_url", "Base URL must be an absolute URI.");
            integration.BaseUrl = request.BaseUrl;
        }
        if (request.MetadataJson != null)
            integration.MetadataJson = request.MetadataJson;
        if (request.IsConfigured is bool configured)
            integration.IsConfigured = configured;
        integration.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Provider {ProviderId} configuration updated by {Actor} approval={Approval}", id, actor, request.ApprovalReference);
        return MapProvider(integration);
    }

    public Task<AdminCommandResultDto> RecordRiskDecisionAsync(AdminRiskDecisionRequest request, string? actor, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Decision))
            throw BadRequest("risk.decision_required", "Risk decision is required.");
        logger.LogInformation("Risk decision {Decision} recorded by {Actor}: {Reason}", request.Decision, actor, request.Reason);
        return Task.FromResult(new AdminCommandResultDto(true, "risk.decision", Guid.Empty, request.Decision, request.Reason, request.IdempotencyKey, request.ApprovalReference));
    }

    /// <summary>
    /// The merchant hears about a staff-approved refund like any other. Staff notes are not sent.
    /// Never fails the approval: the money has already moved.
    /// </summary>
    private async Task NotifyRefundCompletedAsync(Transaction refund, CancellationToken ct)
    {
        if (refund.PaymentIntentId is not Guid intentId)
            return;

        try
        {
            var intent = await db.PaymentIntents.AsNoTracking().FirstOrDefaultAsync(i => i.Id == intentId, ct);
            if (intent != null)
                await outbox.EnqueueRefundEventAsync(intent, refund, "refund.completed", reason: null, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to enqueue refund.completed for approved refund {RefundId}", refund.Id);
        }
    }

    private async Task ValidateRefundableAsync(Transaction refund, CancellationToken ct)
    {
        if (refund.PaymentIntentId is not Guid intentId)
            throw BadRequest("refund.missing_intent", "Refund is not linked to a payment intent.");
        var intent = await db.PaymentIntents.AsNoTracking().FirstOrDefaultAsync(i => i.Id == intentId, ct)
                     ?? throw NotFound("intent.not_found", "Payment intent was not found.");
        var already = await db.Transactions.AsNoTracking()
            .Where(t => t.PaymentIntentId == intentId && t.Type == "refund" && t.Status == "succeeded" && t.Id != refund.Id)
            .SumAsync(t => (long?)t.Amount, ct) ?? 0;
        var remaining = intent.Amount - already;
        if (refund.Amount > remaining)
            throw BadRequest("refund.exceeds_balance", $"Refund amount {refund.Amount} exceeds refundable balance {remaining}.");
        _ = refundService;
    }

    private async Task PostRefundEntriesOnExistingTransactionAsync(Transaction refund, Guid intentId, string? reason, CancellationToken ct)
    {
        var intent = await db.PaymentIntents.FirstOrDefaultAsync(i => i.Id == intentId, ct)
                     ?? throw NotFound("intent.not_found", "Payment intent was not found.");
        var merchantAccount = await db.LedgerAccounts.FirstOrDefaultAsync(
            a => a.MerchantId == intent.MerchantId && a.Type == "merchant_balance" && a.Currency == intent.Currency, ct)
            ?? throw BadRequest("ledger.merchant_account_missing", "Merchant ledger account is missing; refund cannot be posted.");
        var clearing = await db.LedgerAccounts.FirstOrDefaultAsync(
            a => a.MerchantId == null && a.Type == "external_clearing" && a.Currency == intent.Currency, ct);
        if (clearing == null)
        {
            clearing = new LedgerAccount
            {
                MerchantId = null,
                Type = "external_clearing",
                Currency = intent.Currency,
                Name = "Receivable Clearing"
            };
            db.LedgerAccounts.Add(clearing);
            await db.SaveChangesAsync(ct);
        }

        db.LedgerEntries.Add(new LedgerEntry
        {
            AccountId = merchantAccount.Id,
            TransactionId = refund.Id,
            Amount = refund.Amount,
            Currency = intent.Currency,
            EntryType = "debit",
            Description = reason ?? $"Debit merchant balance for refund {intent.MerchantOrderId}"
        });
        db.LedgerEntries.Add(new LedgerEntry
        {
            AccountId = clearing.Id,
            TransactionId = refund.Id,
            Amount = refund.Amount,
            Currency = intent.Currency,
            EntryType = "credit",
            Description = reason ?? $"Credit clearing for refund {intent.MerchantOrderId}"
        });
    }

    private async Task<Transaction> RequireRefund(Guid id, CancellationToken ct) =>
        await db.Transactions.FirstOrDefaultAsync(t => t.Id == id && t.Type == "refund", ct)
        ?? throw NotFound("refund.not_found", "Refund was not found.");

    private async Task<Payout> RequirePayout(Guid id, CancellationToken ct) =>
        await db.Payouts.FirstOrDefaultAsync(p => p.Id == id, ct)
        ?? throw NotFound("payout.not_found", "Payout was not found.");

    private static AdminProviderIntegrationDto MapProvider(AllTech.Payments.Infrastructure.Models.Providers.ProviderIntegration p) =>
        new(p.Id, p.ProviderCode, p.DisplayName, p.ProviderType, p.Status, p.IsConfigured, p.BaseUrl, null);

    private static string AppendActor(string? current, string action, string? actor, string? reason, string? approval)
    {
        var stamp = $"{action} by {actor ?? "system"} at {DateTime.UtcNow:O}";
        if (!string.IsNullOrWhiteSpace(reason)) stamp += $"; reason={reason}";
        if (!string.IsNullOrWhiteSpace(approval)) stamp += $"; approval={approval}";
        return string.IsNullOrWhiteSpace(current) ? stamp : $"{current} | {stamp}";
    }

    /// <summary>
    /// Runs through the context's execution strategy: with EnableRetryOnFailure, a plain
    /// BeginTransactionAsync throws "does not support user-initiated transactions".
    /// </summary>
    private Task WithTransactionAsync(Func<Task> action, CancellationToken ct)
        => PaymentDbTransactions.RunAsync(db, action, ct);

    private static DomainException NotFound(string code, string message) => new(StatusCodes.Status404NotFound, code, message);
    private static DomainException BadRequest(string code, string message) => new(StatusCodes.Status400BadRequest, code, message);
    private static DomainException Conflict(string code, string message) => new(StatusCodes.Status409Conflict, code, message);
}
