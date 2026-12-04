using AllTech.Payments.Implementation.Providers.DTOs;

namespace AllTech.Payments.Implementation.Providers.MockProvider;

/// <summary>
/// Decides which scripted outcome the mock provider returns. The default
/// implementation follows <see cref="MockProviderOptions"/>; tests substitute
/// their own policy to script arbitrary sequences (e.g. timeout then success)
/// without any global state.
/// </summary>
public interface IMockOutcomePolicy
{
    MockOutcome ForCreate(CreatePaymentRequestDto request);

    MockOutcome ForQuery(string providerReference);
}
