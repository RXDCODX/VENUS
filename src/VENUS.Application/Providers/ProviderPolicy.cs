namespace VENUS.Application.Providers;

/// <summary>Per-provider operational limits and access requirements.</summary>
public sealed record ProviderPolicy(
    int DefaultLimit,
    int MaxLimit,
    int RequestsPerSecond,
    bool RequiresUserAgent,
    bool RequiresAuth,
    MediaFetchMode MediaMode,
    IReadOnlyList<string> MediaHostAllowlist,
    int MaxPageDepth);
