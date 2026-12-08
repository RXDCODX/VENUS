namespace VENUS.Application.Providers;

/// <summary>Outcome of a provider search; anything but Success/Empty carries no posts.</summary>
public enum ProviderSearchState
{
    Success,
    Empty,
    Unsupported,
    Unauthorized,
    RateLimited,
    UpstreamError,
    Unavailable,
    Timeout,
    InvalidResponse
}
