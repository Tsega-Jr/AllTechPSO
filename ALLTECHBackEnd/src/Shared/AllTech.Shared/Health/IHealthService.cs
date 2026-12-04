using AllTech.Shared.ApiResponse;

namespace AllTech.Shared.Health;

public interface IHealthService
{
    Task<PingResponse> GetPingAsync(CancellationToken cancellationToken = default);
}