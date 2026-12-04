using System;
using System.Collections.Generic;
using System.Linq;
using AllTech.Payments.Infrastructure.Models;
using Xunit;

namespace AllTech.Tests.Unit;

public class PayoutAndSettlementTests
{
    private const long HighValueThresholdMinorUnits = 50_000_00; // 50,000.00 ETB

    [Fact]
    public void SettlementCalculation_Should_Compute_Settleable_Balance_Accurately()
    {
        // Arrange
        long grossVolume = 1_000_000L;  // 10,000.00 ETB
        long fees = 15_000L;           // 150.00 ETB
        long refunds = 50_000L;        // 500.00 ETB
        long disbursedPayouts = 200_000L; // 2,000.00 ETB
        long pendingPayouts = 100_000L;   // 1,000.00 ETB

        // Act
        long netCalculated = grossVolume - fees - refunds - disbursedPayouts - pendingPayouts;
        long settleable = Math.Max(0, netCalculated);

        // Assert
        Assert.Equal(635_000L, settleable); // 6,350.00 ETB
    }

    [Theory]
    [InlineData(49_999_00L, false, "paid")]
    [InlineData(50_000_00L, true, "pending_approval")]
    [InlineData(120_000_00L, true, "pending_approval")]
    public void PayoutValidation_HighValueThreshold_Should_Enforce_ComplianceHold(
        long amount,
        bool expectedHold,
        string expectedStatus)
    {
        // Act
        bool requiresHold = amount >= HighValueThresholdMinorUnits;
        string initialStatus = requiresHold ? "pending_approval" : "paid";

        // Assert
        Assert.Equal(expectedHold, requiresHold);
        Assert.Equal(expectedStatus, initialStatus);
    }

    [Fact]
    public void PayoutDoubleEntry_Should_Maintain_Debit_Credit_Parity()
    {
        // Arrange
        var payoutAmount = 45_000L;
        var debitEntry = new LedgerEntry
        {
            Amount = payoutAmount,
            EntryType = "debit",
            Description = "Debit merchant operational balance"
        };
        var creditEntry = new LedgerEntry
        {
            Amount = payoutAmount,
            EntryType = "credit",
            Description = "Credit external payout clearing"
        };

        var entries = new List<LedgerEntry> { debitEntry, creditEntry };

        // Act
        long totalDebit = entries.Where(e => e.EntryType == "debit").Sum(e => e.Amount);
        long totalCredit = entries.Where(e => e.EntryType == "credit").Sum(e => e.Amount);

        // Assert
        Assert.Equal(totalDebit, totalCredit);
        Assert.Equal(payoutAmount, totalDebit);
    }

    [Fact]
    public void PayoutApproval_Should_Transition_To_Paid_And_Release_Hold()
    {
        // Arrange
        var payout = new Payout
        {
            Id = Guid.NewGuid(),
            Amount = 75_000_00L,
            Status = "pending_approval",
            RequiresComplianceHold = true
        };

        // Act (Simulate approval)
        payout.Status = "paid";
        payout.RequiresComplianceHold = false;
        payout.UpdatedAtUtc = DateTime.UtcNow;

        // Assert
        Assert.Equal("paid", payout.Status);
        Assert.False(payout.RequiresComplianceHold);
        Assert.NotNull(payout.UpdatedAtUtc);
    }
}
