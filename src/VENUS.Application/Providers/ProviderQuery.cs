using VENUS.Domain.Enums;

namespace VENUS.Application.Providers;

/// <summary>
/// Provider-neutral search request. <paramref name="Cursor"/> is opaque to callers: it is whatever the
/// upstream returned last time (offset, page token, timestamp) and only the adapter may interpret it.
/// </summary>
/// <param name="AllowedRatings">
/// Extension point for adapters that can filter by rating on the provider API side. In P0 the filtering is
/// done by the calling code, so an adapter may ignore this value.
/// </param>
/// <param name="UnknownPolicy">
/// Extension point for adapters that can filter unknown ratings on the provider API side. In P0 the calling
/// code applies this policy, so an adapter may ignore it.
/// </param>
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
    /// <remarks>
    /// Together with <see cref="UnknownPolicy"/> this is an extension point for adapters that can filter by
    /// rating on the provider API side. In P0 the filtering is done by the calling code, so an adapter is free
    /// to ignore both members.
    /// </remarks>
    public IReadOnlySet<ImageRating> AllowedRatings { get; init; } = AllowedRatings ?? NoRatings;
}
