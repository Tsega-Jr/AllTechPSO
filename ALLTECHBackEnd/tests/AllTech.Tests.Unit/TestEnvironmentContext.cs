using AllTech.Shared.Enums;
using AllTech.Shared.Http;

namespace AllTech.Tests.Unit;

/// <summary>Shared IEnvironmentContext stub for unit tests.</summary>
public sealed class TestEnvironmentContext : IEnvironmentContext
{
    public bool IsSandbox { get; set; } = true;

    public AppEnvironment Current => IsSandbox ? AppEnvironment.Development : AppEnvironment.Production;
}
