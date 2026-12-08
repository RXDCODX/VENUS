using VENUS.Domain.Enums;

namespace VENUS.Application.Providers;

/// <summary>
/// Provider-neutral search request. <paramref name="Cursor"/> is opaque to callers: it is whatever the
/// upstream returned last time (offset, page token, timestamp) and only the adapter may interpret it.
/// </summary>
public sealed record ProviderQuery(
    IReadOnlyList<string> Tags,
    int Limit,
    string? Cursor,
    bool Randomize,
    IReadOnlySet<ImageRating>? AllowedRatings = null,
    UnknownRatingPolicy UnknownPolicy = UnknownRatingPolicy.Allow)
{
    private static readonly IReadOnlySet<ImageRating> NoRatings = new HashSet<ImageRating>();

    /// <summary>An empty set means "no rating restriction" so adapters take the provider default.</summary>
    public IReadOnlySet<ImageRating> AllowedRatings { get; init; } = AllowedRatings ?? NoRatings;
}
