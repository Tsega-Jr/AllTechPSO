namespace AllTech.Payments.Implementation.Providers.MockProvider;

/// <summary>
/// Scripted outcomes the mock provider can return. Every real-provider
/// behaviour that contract tests need to exercise has an outcome here —
/// including the failure modes real adapters must survive.
/// </summary>
public enum MockOutcome
{
    /// <summary>Payment accepted and immediately paid (synchronous-style flow).</summary>
    Succeed,

    /// <summary>
    /// Payment accepted like a real wallet push; completion is expected later
    /// via provider webhook or a status query (async flow).
    /// </summary>
    Pending,

    /// <summary>Provider declines the payment.</summary>
    Fail,

    /// <summary>Provider returns a server error (HTTP 500-equivalent).</summary>
    ServerError,

    /// <summary>
    /// Provider never responds — simulated as a cancelled request, exactly how
    /// an <see cref="System.Threading.Tasks.TaskCanceledException"/> from a real
    /// HttpClient timeout surfaces to the caller.
    /// </summary>
    Timeout
}
