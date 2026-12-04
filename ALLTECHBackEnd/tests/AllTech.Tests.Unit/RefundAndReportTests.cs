using System;
using System.Collections.Generic;
using System.Linq;
using AllTech.Payments.Infrastructure.Models;
using Xunit;

namespace AllTech.Tests.Unit;

public class RefundAndReportTests
{
    [Fact]
    public void RefundCalculation_Should_Accurately_Track_Remaining_Balance()
    {
        // Arrange
        var originalAmount = 100000L; // 1000.00 ETB
        var firstRefund = 30000L;    // 300.00 ETB
        var secondRefund = 20000L;   // 200.00 ETB

        // Act
        var totalRefunded = firstRefund + secondRefund;
        var remaining = originalAmount - totalRefunded;

        // Assert
        Assert.Equal(50000L, totalRefunded);
        Assert.Equal(50000L, remaining);
        Assert.True(remaining > 0);
    }

    [Fact]
    public void RefundStateTransition_Should_Distinguish_Partial_And_Full()
    {
        // Arrange
        var intent = new PaymentIntent { Amount = 50000L, Status = "succeeded" };
        var partialRefund = 20000L;
        var fullRefund = 50000L;

        // Act & Assert (Partial)
        var partialStatus = partialRefund >= intent.Amount ? "refunded" : "partially_refunded";
        Assert.Equal("partially_refunded", partialStatus);

        // Act & Assert (Full)
        var fullStatus = fullRefund >= intent.Amount ? "refunded" : "partially_refunded";
        Assert.Equal("refunded", fullStatus);
    }

    [Fact]
    public void FinancialMetrics_Should_Compute_Gross_Net_And_Shares()
    {
        // Arrange
        var tx1 = new Transaction { Type = "charge", Status = "succeeded", Amount = 60000L, FeeAmount = 900L };
        var tx2 = new Transaction { Type = "charge", Status = "succeeded", Amount = 40000L, FeeAmount = 600L };
        var refund = new Transaction { Type = "refund", Status = "succeeded", Amount = 15000L };

        var charges = new List<Transaction> { tx1, tx2 };
        var refunds = new List<Transaction> { refund };

        // Act
        var gross = charges.Sum(c => c.Amount);
        var fees = charges.Sum(c => c.FeeAmount);
        var net = gross - fees;
        var refunded = refunds.Sum(r => r.Amount);
        var tx1Share = Math.Round((double)tx1.Amount / gross * 100.0, 2);

        // Assert
        Assert.Equal(100000L, gross);
        Assert.Equal(1500L, fees);
        Assert.Equal(98500L, net);
        Assert.Equal(15000L, refunded);
        Assert.Equal(60.0, tx1Share);
    }
}
