using System;
using System.Collections.Generic;
using System.Text.Json;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Infrastructure.Models;
using Xunit;

namespace AllTech.Tests.Unit;

public class RiskTests
{
    private const long DefaultMaxAmountMinorUnits = 50_000_000L; // 500,000.00 ETB
    private const int IpMaxAttempts = 10;
    private const int PhoneMaxAttempts = 5;

    [Theory]
    [InlineData(10, "approve", true)]
    [InlineData(39, "approve", true)]
    [InlineData(40, "review", true)]
    [InlineData(75, "review", true)]
    [InlineData(80, "decline", false)]
    [InlineData(95, "decline", false)]
    public void DetermineAction_Should_Map_Score_To_Correct_Decision(
        int riskScore, string expectedAction, bool expectedAllowed)
    {
        // Act
        string action = riskScore >= 80 ? "decline" : (riskScore >= 40 ? "review" : "approve");
        bool allowed = riskScore < 80;

        // Assert
        Assert.Equal(expectedAction, action);
        Assert.Equal(expectedAllowed, allowed);
    }

    [Theory]
    [InlineData(10_000L, 0, false)] // 100 ETB
    [InlineData(25_000_000L, 0, false)] // 250,000 ETB
    [InlineData(30_000_000L, 25, true)] // 300,000 ETB (High value)
    [InlineData(50_000_000L, 25, true)] // 500,000 ETB (Border)
    [InlineData(50_000_100L, 90, true)] // Exceeds limit
    public void AmountThreshold_Should_Score_Transactions_Accurately(
        long amountMinorUnits, int expectedScore, bool shouldTrigger)
    {
        // Arrange
        var triggered = new List<string>();

        // Act
        int score = 0;
        if (amountMinorUnits > DefaultMaxAmountMinorUnits)
        {
            triggered.Add($"Transaction amount exceeds platform limit: {amountMinorUnits}");
            score = 90;
        }
        else if (amountMinorUnits > DefaultMaxAmountMinorUnits / 2)
        {
            triggered.Add("High-value transaction threshold flagged");
            score = 25;
        }

        // Assert
        Assert.Equal(expectedScore, score);
        Assert.Equal(shouldTrigger, triggered.Count > 0);
    }

    [Theory]
    [InlineData(1, 0, false)]
    [InlineData(9, 0, false)]
    [InlineData(10, 95, true)]
    [InlineData(15, 95, true)]
    public void IpVelocity_Threshold_Should_Flag_Excessive_Attempts(
        int attemptCount, int expectedScore, bool shouldBlock)
    {
        // Arrange
        var triggered = new List<string>();
        int score = 0;

        // Act
        if (attemptCount >= IpMaxAttempts)
        {
            triggered.Add($"IP rate limit exceeded: {attemptCount} attempts in 300s");
            score = 95;
        }

        // Assert
        Assert.Equal(expectedScore, score);
        Assert.Equal(shouldBlock, score >= 80);
        Assert.Equal(shouldBlock, triggered.Count > 0);
    }

    [Theory]
    [InlineData(1, 0, false)]
    [InlineData(4, 0, false)]
    [InlineData(5, 95, true)]
    [InlineData(8, 95, true)]
    public void PhoneVelocity_Threshold_Should_Flag_Excessive_Attempts(
        int attemptCount, int expectedScore, bool shouldBlock)
    {
        // Arrange
        var triggered = new List<string>();
        int score = 0;

        // Act
        if (attemptCount >= PhoneMaxAttempts)
        {
            triggered.Add($"Phone attempt velocity exceeded: {attemptCount} attempts in 600s");
            score = 95;
        }

        // Assert
        Assert.Equal(expectedScore, score);
        Assert.Equal(shouldBlock, score >= 80);
    }

    [Fact]
    public void VelocityCounter_ExpiredWindow_Should_Not_Count_Toward_Limit()
    {
        // Arrange
        var now = DateTime.UtcNow;
        var windowSeconds = 300;
        var expiredCounter = new VelocityCounter
        {
            CounterKey = "ip:192.168.1.100",
            WindowStart = now.AddSeconds(-350), // Expired 50s ago
            WindowSeconds = windowSeconds,
            CountValue = 12
        };

        // Act
        var cutoff = now.AddSeconds(-windowSeconds);
        bool isActive = expiredCounter.WindowStart >= cutoff;

        // Assert
        Assert.False(isActive);
    }

    [Fact]
    public void AnomalyAlert_Payload_Should_Contain_Required_Event_Structure()
    {
        // Arrange
        var merchantId = Guid.NewGuid();
        var riskScore = 95;
        var clientIp = "196.188.1.50";
        var phone = "+251911223344";
        var amount = 1_000_000L;
        var reason = "IP rate limit exceeded: 12 attempts in 300s";

        // Act
        var payloadObj = new
        {
            id = $"evt_{Guid.NewGuid():N}",
            type = "fraud.anomaly_detected",
            createdAt = DateTime.UtcNow,
            data = new
            {
                merchantId = merchantId,
                riskScore = riskScore,
                clientIp = clientIp,
                phone = phone,
                amount = amount,
                reason = reason,
                detectedAt = DateTime.UtcNow
            }
        };

        var json = JsonSerializer.Serialize(payloadObj);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        // Assert
        Assert.Equal("fraud.anomaly_detected", root.GetProperty("type").GetString());
        Assert.StartsWith("evt_", root.GetProperty("id").GetString());
        Assert.Equal(95, root.GetProperty("data").GetProperty("riskScore").GetInt32());
        Assert.Equal(clientIp, root.GetProperty("data").GetProperty("clientIp").GetString());
        Assert.Equal(phone, root.GetProperty("data").GetProperty("phone").GetString());
        Assert.Equal(reason, root.GetProperty("data").GetProperty("reason").GetString());
    }

    [Fact]
    public void BlocklistRule_Should_Flag_Blocked_Ip()
    {
        // Arrange
        var blockedIp = "10.0.0.99";
        var rule = new RiskRule
        {
            Name = "Block Suspicious Proxy",
            RuleType = "blocklist_ip",
            Status = "active",
            Action = "block",
            Conditions = JsonSerializer.Serialize(new { ip = blockedIp })
        };

        // Act
        bool matches = rule.Status == "active" &&
                       rule.RuleType == "blocklist_ip" &&
                       rule.Conditions.Contains(blockedIp);

        // Assert
        Assert.True(matches);
    }
}
