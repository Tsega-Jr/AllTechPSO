using System.Globalization;

namespace AllTech.Shared.Models;

/// <summary>
/// Immutable monetary value object supporting multi-currency calculations and strict precision.
/// </summary>
public readonly record struct Money : IComparable<Money>, IComparable
{
    public const string DefaultCurrency = "ETB";
    public const int DefaultDecimals = 2;

    public decimal Amount { get; }
    public string Currency { get; }

    public Money(decimal amount, string currency = DefaultCurrency)
    {
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
        {
            throw new ArgumentException("Currency must be a valid 3-letter ISO code.", nameof(currency));
        }

        Currency = currency.Trim().ToUpperInvariant();
        Amount = decimal.Round(amount, GetDecimalPlaces(Currency), MidpointRounding.ToEven);
    }

    public static Money Zero(string currency = DefaultCurrency) => new(0m, currency);

    public static Money FromDecimal(decimal amount, string currency = DefaultCurrency) => new(amount, currency);

    public static Money FromMinorUnits(long minorUnits, string currency = DefaultCurrency)
    {
        var decimals = GetDecimalPlaces(currency);
        var divisor = (decimal)Math.Pow(10, decimals);
        return new Money(minorUnits / divisor, currency);
    }

    public long ToMinorUnits()
    {
        var decimals = GetDecimalPlaces(Currency);
        var multiplier = (decimal)Math.Pow(10, decimals);
        return (long)decimal.Round(Amount * multiplier, 0, MidpointRounding.ToEven);
    }

    public bool IsZero => Amount == 0m;
    public bool IsPositive => Amount > 0m;
    public bool IsNegative => Amount < 0m;

    public static Money operator +(Money left, Money right)
    {
        EnsureSameCurrency(left, right);
        return new Money(left.Amount + right.Amount, left.Currency);
    }

    public static Money operator -(Money left, Money right)
    {
        EnsureSameCurrency(left, right);
        return new Money(left.Amount - right.Amount, left.Currency);
    }

    public static Money operator *(Money money, decimal factor)
        => new(money.Amount * factor, money.Currency);

    public static Money operator *(decimal factor, Money money)
        => new(money.Amount * factor, money.Currency);

    public static Money operator /(Money money, decimal divisor)
    {
        if (divisor == 0m)
        {
            throw new DivideByZeroException("Cannot divide Money by zero.");
        }
        return new Money(money.Amount / divisor, money.Currency);
    }

    public static bool operator >(Money left, Money right)
    {
        EnsureSameCurrency(left, right);
        return left.Amount > right.Amount;
    }

    public static bool operator <(Money left, Money right)
    {
        EnsureSameCurrency(left, right);
        return left.Amount < right.Amount;
    }

    public static bool operator >=(Money left, Money right)
    {
        EnsureSameCurrency(left, right);
        return left.Amount >= right.Amount;
    }

    public static bool operator <=(Money left, Money right)
    {
        EnsureSameCurrency(left, right);
        return left.Amount <= right.Amount;
    }

    public int CompareTo(Money other)
    {
        EnsureSameCurrency(this, other);
        return Amount.CompareTo(other.Amount);
    }

    public int CompareTo(object? obj)
    {
        if (obj is null) return 1;
        if (obj is Money other) return CompareTo(other);
        throw new ArgumentException($"Object must be of type {nameof(Money)}");
    }

    public override string ToString()
        => $"{Amount.ToString($"F{GetDecimalPlaces(Currency)}", CultureInfo.InvariantCulture)} {Currency}";

    private static void EnsureSameCurrency(Money a, Money b)
    {
        if (!string.Equals(a.Currency, b.Currency, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Cannot operate on different currencies: '{a.Currency}' and '{b.Currency}'.");
        }
    }

    public static int GetDecimalPlaces(string currency) => currency.ToUpperInvariant() switch
    {
        "BHD" or "JOD" or "KWD" or "OMR" or "TND" => 3, // 3-decimal currencies
        "JPY" or "KRW" or "UGX" or "VND" => 0,          // zero-decimal currencies
        _ => 2                                          // standard 2 decimals (ETB, USD, EUR, GBP, etc.)
    };
}
