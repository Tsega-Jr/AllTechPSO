using AllTech.Shared.ApiResponse;
using AllTech.Shared.Health;

namespace AllTech.Shared.Health;

public class HealthService : IHealthService
{
    public const string ServiceName = "AllTech API";
    public const string Version = "v1";
    public const string Database = "postgresql";

    public Task<PingResponse> GetPingAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(new PingResponse(ServiceName, Version, "healthy", Database, DateTime.UtcNow));
}