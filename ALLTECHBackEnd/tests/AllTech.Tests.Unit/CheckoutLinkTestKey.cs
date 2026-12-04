using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using AllTech.Payments.Implementation.Security;

namespace AllTech.Tests.Unit;

/// <summary>
/// Checkout links are encrypted with a key from the environment and fail closed without one.
/// The unit tests run with a throwaway key so intent creation can issue links.
/// </summary>
internal static class CheckoutLinkTestKey
{
    [ModuleInitializer]
    internal static void Install()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(CheckoutLinkCipher.KeyEnvironmentVariable)))
        {
            Environment.SetEnvironmentVariable(
                CheckoutLinkCipher.KeyEnvironmentVariable,
                Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        }
    }
}
