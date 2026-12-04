using AllTech.Shared.Enums;

namespace AllTech.Shared.Http;

public interface IEnvironmentContext
{
    AppEnvironment Current { get; }
    bool IsSandbox { get; }
}
