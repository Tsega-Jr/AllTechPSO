using AllTech.Shared.Models;

namespace AllTech.Tests.Unit;

public class MoneyTests
{
    [Fact]
    public void FromDecimal_NormalizesDecimalPlaces()
    {
        var money = Money.FromDecimal(123.456m, "ETB");
        Assert.Equal(123.46m, money.Amount);
        Assert.Equal("ETB", money.Currency);
    }

    [Fact]
    public void FromMinorUnits_CalculatesCorrectDecimal()
    {
        var money = Money.FromMinorUnits(50000, "ETB"); // 500 ETB
        Assert.Equal(500.00m, money.Amount);
        Assert.Equal("ETB", money.Currency);
        Assert.Equal(50000, money.ToMinorUnits());
    }

    [Fact]
    public void MinorUnits_ConvertsZeroDecimalCurrencies()
    {
        var money = Money.FromMinorUnits(1500, "JPY"); // JPY has 0 decimals
        Assert.Equal(1500m, money.Amount);
        Assert.Equal("JPY", money.Currency);
        Assert.Equal(1500, money.ToMinorUnits());
    }

    [Fact]
    public void Addition_SameCurrency_Succeeds()
    {
        var m1 = new Money(100.50m, "ETB");
        var m2 = new Money(50.25m, "ETB");

        var result = m1 + m2;
        Assert.Equal(150.75m, result.Amount);
        Assert.Equal("ETB", result.Currency);
    }

    [Fact]
    public void Addition_DifferentCurrency_ThrowsInvalidOperationException()
    {
        var etb = new Money(100m, "ETB");
        var usd = new Money(100m, "USD");

        Assert.Throws<InvalidOperationException>(() => etb + usd);
    }

    [Fact]
    public void Subtraction_SameCurrency_Succeeds()
    {
        var m1 = new Money(100.50m, "ETB");
        var m2 = new Money(50.25m, "ETB");

        var result = m1 - m2;
        Assert.Equal(50.25m, result.Amount);
    }

    [Fact]
    public void Multiplication_And_Division_Succeeds()
    {
        var m = new Money(100m, "ETB");

        Assert.Equal(200m, (m * 2).Amount);
        Assert.Equal(50m, (m / 2).Amount);
    }

    [Fact]
    public void DivideByZero_ThrowsDivideByZeroException()
    {
        var m = new Money(100m, "ETB");
        Assert.Throws<DivideByZeroException>(() => m / 0m);
    }

    [Fact]
    public void Comparisons_WorkCorrectly()
    {
        var smaller = new Money(10m, "ETB");
        var larger = new Money(20m, "ETB");

        Assert.True(larger > smaller);
        Assert.True(smaller < larger);
        Assert.True(larger >= smaller);
        Assert.True(smaller <= larger);
        Assert.Equal(1, larger.CompareTo(smaller));
    }

    [Fact]
    public void InvalidCurrencyCode_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => new Money(100m, "INVALID"));
        Assert.Throws<ArgumentException>(() => new Money(100m, ""));
    }

    [Fact]
    public void ToString_FormatsWithCurrency()
    {
        var m = new Money(1234.50m, "ETB");
        Assert.Equal("1234.50 ETB", m.ToString());
    }
}
