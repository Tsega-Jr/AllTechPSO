namespace AllTech.Payments.Implementation.Providers.MockProvider;

/// <summary>
/// Configuration for the developer mock provider. Bound from the "MockProvider"
/// configuration section. Sandbox-only: the mock adapter refuses to run
/// outside a sandbox environment regardless of these settings.
/// </summary>
public class MockProviderOptions
{
    /// <summary>Outcome returned by <c>CreatePaymentAsync</c> for new payments.</summary>
    public MockOutcome DefaultOutcome { get; set; } = MockOutcome.Succeed;

    /// <summary>
    /// How many status queries stay pending before <c>QueryPaymentAsync</c>
    /// reports paid, when <see cref="DefaultOutcome"/> is
    /// <see cref="MockOutcome.Pending"/>.
    /// </summary>
    public int PendingQueryCount { get; set; }

    /// <summary>
    /// Artificial latency in milliseconds applied before responding, for
    /// latency and timeout tests.
    /// </summary>
    public int SimulatedLatencyMs { get; set; }
}
