using AllTech.Payments.Implementation.Providers.DTOs;

namespace AllTech.Payments.Implementation.Providers.MockProvider;

/// <summary>
/// Default outcome policy: every create payment returns
/// <see cref="MockProviderOptions.DefaultOutcome"/>; queries report paid
/// immediately unless the default outcome is <see cref="MockOutcome.Pending"/>,
/// in which case they stay pending for
/// <see cref="MockProviderOptions.PendingQueryCount"/> polls. Tests inject
/// their own <see cref="IMockOutcomePolicy"/> for scripted sequences.
/// </summary>
public class MockOutcomePolicy : IMockOutcomePolicy
{
    private readonly MockProviderOptions _options;
    private int _queryCount;

    public MockOutcomePolicy(MockProviderOptions options)
    {
        _options = options;
    }

    public MockOutcome ForCreate(CreatePaymentRequestDto request) => _options.DefaultOutcome;

    public MockOutcome ForQuery(string providerReference)
    {
        if (_options.DefaultOutcome != MockOutcome.Pending)
            return MockOutcome.Succeed;

        return _queryCount++ < _options.PendingQueryCount
            ? MockOutcome.Pending
            : MockOutcome.Succeed;
    }
}
