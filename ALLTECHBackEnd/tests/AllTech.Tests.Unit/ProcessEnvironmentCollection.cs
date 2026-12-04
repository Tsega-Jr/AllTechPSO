namespace AllTech.Tests.Unit;

/// <summary>
/// Tests that change process-wide environment variables (AllTech_CHECKOUT_URL, AllTech_CHECKOUT_LINK_KEY)
/// belong to this collection. xUnit runs test classes in parallel, and a set-then-restore in one class
/// used to land in the middle of another class's test, which made e.g.
/// TelebirrAdapterTests.Create_In_Sandbox_Redirects_To_Hosted_Checkout_Not_Backend fail at random.
/// DisableParallelization runs these on their own, never alongside any other test.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProcessEnvironmentCollection
{
    public const string Name = "Process environment";
}
