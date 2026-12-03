namespace Venera.Domain.Enums;

public enum MatoiSearchState
{
    Success,
    Empty,
    Unauthorized,
    RateLimited,
    UpstreamError,
    GatewayUnavailable,
    Timeout,
    InvalidResponse
}
