namespace AllTech.Payments.Implementation.Providers.ProviderAdapters;

/// <summary>
/// Absolute base URL of the hosted checkout app. Simulated provider redirects must point here,
/// never at a relative path, which a browser would resolve against the backend host.
/// </summary>
internal static class CheckoutBaseUrl
{
    public static string Get() =>
        (Environment.GetEnvironmentVariable("AllTech_CHECKOUT_URL") ?? "http://localhost:7074").TrimEnd('/');
}
