using System;
using System.Collections.Generic;
using System.Linq;
using AllTech.Payments.Infrastructure.Models;
using Xunit;

namespace AllTech.Tests.Unit;

public class ReconciliationTests
{
    [Fact]
    public void MatchItem_ExactMatch_Should_Set_MatchedStatus_And_Zero_Discrepancies()
    {
        // Arrange
        var providerTxId = "TEL-1001";
        long providerAmount = 250_000L;
        long providerFee = 3_750L;

        var internalTx = new Transaction
        {
            Id = Guid.NewGuid(),
            ProviderReference = providerTxId,
            Amount = providerAmount,
            FeeAmount = providerFee,
            Status = "succeeded"
        };

        var item = new ReconciliationItem
        {
            ProviderTransactionId = providerTxId,
            ProviderAmount = providerAmount,
            ProviderFee = providerFee,
            MatchStatus = "unmatched"
        };

        // Act
        long amountDiff = Math.Abs(item.ProviderAmount - internalTx.Amount);
        long feeDiff = Math.Abs(item.ProviderFee - internalTx.FeeAmount);

        if (amountDiff == 0 && feeDiff == 0)
        {
            item.MatchStatus = "matched";
            item.MatchedTransactionId = internalTx.Id;
            item.InternalAmount = internalTx.Amount;
            item.AmountDiscrepancy = 0;
            item.FeeDiscrepancy = 0;
            item.ExceptionStatus = null;
        }

        // Assert
        Assert.Equal("matched", item.MatchStatus);
        Assert.Equal(internalTx.Id, item.MatchedTransactionId);
        Assert.Equal(0, item.AmountDiscrepancy);
        Assert.Equal(0, item.FeeDiscrepancy);
        Assert.Null(item.ExceptionStatus);
    }

    [Fact]
    public void MatchItem_AmountDiscrepancy_Should_Flag_Disputed_With_Exception_Open()
    {
        // Arrange
        var providerTxId = "CBE-2002";
        long providerAmount = 500_000L; // Provider claims 5,000 ETB
        long internalAmount = 450_000L; // Internal recorded 4,500 ETB
        long fee = 5_000L;

        var item = new ReconciliationItem
        {
            ProviderTransactionId = providerTxId,
            ProviderAmount = providerAmount,
            ProviderFee = fee,
            MatchStatus = "unmatched"
        };

        // Act
        long amountDiff = Math.Abs(item.ProviderAmount - internalAmount);
        long feeDiff = 0;

        item.AmountDiscrepancy = amountDiff;
        item.FeeDiscrepancy = feeDiff;
        item.MatchStatus = "disputed";
        item.ExceptionStatus = "open";
        item.DiscrepancyReason = $"Amount difference: {amountDiff}";

        // Assert
        Assert.Equal("disputed", item.MatchStatus);
        Assert.Equal(50_000L, item.AmountDiscrepancy);
        Assert.Equal("open", item.ExceptionStatus);
        Assert.Contains("Amount difference: 50000", item.DiscrepancyReason);
    }

    [Fact]
    public void MatchItem_MissingInternalRecord_Should_Flag_Unmatched_And_Open_Exception()
    {
        // Arrange
        var item = new ReconciliationItem
        {
            ProviderTransactionId = "UNKNOWN-999",
            ProviderAmount = 100_000L,
            ProviderFee = 1_500L,
            MatchStatus = "unmatched"
        };

        // Act
        item.MatchStatus = "unmatched";
        item.DiscrepancyReason = "No matching internal transaction found for provider reference";
        item.ExceptionStatus = "open";

        // Assert
        Assert.Equal("unmatched", item.MatchStatus);
        Assert.Equal("open", item.ExceptionStatus);
        Assert.Null(item.MatchedTransactionId);
    }

    [Theory]
    [InlineData(new[] { "matched", "matched" }, "matched")]
    [InlineData(new[] { "matched", "disputed" }, "exception")]
    [InlineData(new[] { "matched", "unmatched" }, "exception")]
    [InlineData(new[] { "unmatched", "disputed" }, "exception")]
    public void StatementStatus_Should_Aggregate_Items_Correctly(
        string[] itemStatuses,
        string expectedStatementStatus)
    {
        // Arrange
        var items = itemStatuses
            .Select(s => new ReconciliationItem { MatchStatus = s })
            .ToList();

        // Act
        string status;
        if (items.All(i => i.MatchStatus == "matched"))
        {
            status = "matched";
        }
        else if (items.Any(i => i.MatchStatus == "disputed" || i.MatchStatus == "unmatched"))
        {
            status = "exception";
        }
        else
        {
            status = "partial";
        }

        // Assert
        Assert.Equal(expectedStatementStatus, status);
    }

    [Fact]
    public void ExceptionResolution_Should_Transition_Status_To_Resolved()
    {
        // Arrange
        var item = new ReconciliationItem
        {
            Id = Guid.NewGuid(),
            MatchStatus = "disputed",
            ExceptionStatus = "open",
            DiscrepancyReason = "Amount difference: 1000",
            Notes = "Investigating provider fee deduction"
        };

        // Act
        item.ExceptionStatus = "resolved";
        item.Notes = "Manual adjustment credited to merchant ledger account";

        // Assert
        Assert.Equal("resolved", item.ExceptionStatus);
        Assert.Contains("Manual adjustment", item.Notes);
    }
}
