namespace VENUS.Application.Providers;

/// <summary>Result of <see cref="IImageProvider.SearchAsync"/>; failures never throw, they set <see cref="State"/>.</summary>
public sealed record ProviderSearchResult(
    ProviderSearchState State,
    string ProviderKey,
    IReadOnlyList<ProviderPost> Posts,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    int? RetryAfterSeconds = null)
{
    public static ProviderSearchResult Success(string provider, IReadOnlyList<ProviderPost> posts)
        => new(ProviderSearchState.Success, provider, posts);

    public static ProviderSearchResult Empty(string provider)
        => new(ProviderSearchState.Empty, provider, []);

    /// <summary>The provider cannot serve this query at all (missing capability or unsupported tag combination).</summary>
    public static ProviderSearchResult Unsupported(string provider, string reason)
        => new(ProviderSearchState.Unsupported, provider, [], "unsupported", reason);

    public static ProviderSearchResult Fail(ProviderSearchState state, string provider, string? code, string? message, int? retryAfter = null)
        => new(state, provider, [], code, message, retryAfter);
}
