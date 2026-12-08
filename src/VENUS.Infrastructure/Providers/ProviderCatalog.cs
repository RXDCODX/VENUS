using VENUS.Application.Providers;

namespace VENUS.Infrastructure.Providers;

/// <summary>
/// Static description of every provider the application knows about. In P0 each entry is served by the
/// Matoi gateway adapter; direct adapters are added in a later phase.
/// </summary>
public static class ProviderCatalog
{
    /// <summary>Page ceiling shared by all booru APIs, effectively "no explicit limit".</summary>
    private const int NoPageLimit = 100000;

    // The allowlist stays empty in P0: media bytes always travel through Matoi, so there is no direct host
    // to allow reach to. DirectMediaFetcher introduces per-provider host allowlists together with Direct mode.
    private static readonly IReadOnlyList<string> NoMediaHosts = [];

    private static readonly ProviderDescriptor[] Entries =
    [
        Matoi(
            ProviderKeys.Danbooru,
            "Danbooru",
            ProviderFamily.Danbooru,
            ProviderCapabilities.TagSearch
            | ProviderCapabilities.CharacterTagSearch
            | ProviderCapabilities.RatingFilter
            | ProviderCapabilities.TagCompletion
            | ProviderCapabilities.ScoreOrdering
            | ProviderCapabilities.ReturnsTags,
            defaultLimit: 20,
            maxLimit: 100,
            requestsPerSecond: 2,
            requiresAuth: false),

        Matoi(
            ProviderKeys.Gelbooru,
            "Gelbooru",
            ProviderFamily.Dapi,
            ProviderCapabilities.TagSearch
            | ProviderCapabilities.CharacterTagSearch
            | ProviderCapabilities.RatingFilter
            | ProviderCapabilities.ReturnsTags
            | ProviderCapabilities.RequiresApiKey,
            defaultLimit: 20,
            maxLimit: 100,
            requestsPerSecond: 1,
            requiresAuth: true),

        Matoi(
            ProviderKeys.Safebooru,
            "Safebooru",
            ProviderFamily.Dapi,
            ProviderCapabilities.TagSearch
            | ProviderCapabilities.CharacterTagSearch
            | ProviderCapabilities.RatingFilter
            | ProviderCapabilities.ReturnsTags,
            defaultLimit: 20,
            maxLimit: 100,
            requestsPerSecond: 1,
            requiresAuth: false),

        Matoi(
            ProviderKeys.Yandere,
            "Yande.re",
            ProviderFamily.Moebooru,
            ProviderCapabilities.TagSearch
            | ProviderCapabilities.CharacterTagSearch
            | ProviderCapabilities.RatingFilter
            | ProviderCapabilities.ScoreOrdering
            | ProviderCapabilities.ReturnsTags,
            defaultLimit: 20,
            maxLimit: 100,
            requestsPerSecond: 1,
            requiresAuth: false),

        Matoi(
            ProviderKeys.Konachan,
            "Konachan",
            ProviderFamily.Moebooru,
            ProviderCapabilities.TagSearch
            | ProviderCapabilities.CharacterTagSearch
            | ProviderCapabilities.RatingFilter
            | ProviderCapabilities.ScoreOrdering
            | ProviderCapabilities.ReturnsTags,
            defaultLimit: 20,
            maxLimit: 100,
            requestsPerSecond: 1,
            requiresAuth: false),

        Matoi(
            ProviderKeys.Rule34,
            "Rule34",
            ProviderFamily.Dapi,
            ProviderCapabilities.TagSearch
            | ProviderCapabilities.RatingFilter
            | ProviderCapabilities.ReturnsTags
            | ProviderCapabilities.LegacyKey,
            defaultLimit: 20,
            maxLimit: 100,
            requestsPerSecond: 1,
            requiresAuth: false),

        Matoi(
            ProviderKeys.Realbooru,
            "Realbooru",
            ProviderFamily.Dapi,
            ProviderCapabilities.TagSearch
            | ProviderCapabilities.RatingFilter
            | ProviderCapabilities.ReturnsTags
            | ProviderCapabilities.LegacyKey,
            defaultLimit: 20,
            maxLimit: 100,
            requestsPerSecond: 1,
            requiresAuth: false),

        Matoi(
            ProviderKeys.E621,
            "e621",
            ProviderFamily.CustomApi,
            ProviderCapabilities.TagSearch
            | ProviderCapabilities.RatingFilter
            | ProviderCapabilities.ReturnsTags
            | ProviderCapabilities.LegacyKey,
            defaultLimit: 20,
            maxLimit: 320,
            requestsPerSecond: 1,
            requiresAuth: false)
    ];

    public static IReadOnlyList<ProviderDescriptor> All => Entries;

    public static ProviderDescriptor? Find(string key)
    {
        foreach (var descriptor in Entries)
        {
            if (string.Equals(descriptor.Key, key, StringComparison.OrdinalIgnoreCase)) return descriptor;
        }

        return null;
    }

    private static ProviderDescriptor Matoi(
        string key,
        string displayName,
        ProviderFamily family,
        ProviderCapabilities capabilities,
        int defaultLimit,
        int maxLimit,
        int requestsPerSecond,
        bool requiresAuth)
        => new(
            key,
            displayName,
            family,
            capabilities,
            new ProviderPolicy(
                DefaultLimit: defaultLimit,
                MaxLimit: maxLimit,
                RequestsPerSecond: requestsPerSecond,
                RequiresUserAgent: false,
                RequiresAuth: requiresAuth,
                MediaMode: MediaFetchMode.Matoi,
                MediaHostAllowlist: NoMediaHosts,
                MaxPageDepth: NoPageLimit));
}
