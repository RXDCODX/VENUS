using VENUS.Application.Providers;
using VENUS.Infrastructure.Providers;

namespace VENUS.UnitTests.Providers;

public sealed class ProviderCatalogTests
{
    private static readonly string[] LegacyKeyProviders = [ProviderKeys.Rule34, ProviderKeys.Realbooru, ProviderKeys.E621];

    private static readonly string[] CharacterTagProviders =
    [
        ProviderKeys.Danbooru,
        ProviderKeys.Gelbooru,
        ProviderKeys.Safebooru,
        ProviderKeys.Yandere,
        ProviderKeys.Konachan
    ];

    [Fact]
    public void All_has_eight_entries_with_unique_non_empty_keys()
    {
        var descriptors = ProviderCatalog.All;

        Assert.Equal(8, descriptors.Count);
        Assert.All(descriptors, d => Assert.False(string.IsNullOrWhiteSpace(d.Key)));
        Assert.Equal(descriptors.Count, descriptors.Select(d => d.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Every_entry_key_exists_in_provider_keys()
    {
        Assert.All(ProviderCatalog.All, d => Assert.Contains(d.Key, ProviderKeys.All));
    }

    [Fact]
    public void Limits_and_rate_are_sane()
    {
        Assert.All(ProviderCatalog.All, d =>
        {
            Assert.InRange(d.Policy.DefaultLimit, 1, d.Policy.MaxLimit);
            Assert.True(d.Policy.RequestsPerSecond >= 1);
        });
    }

    [Fact]
    public void Legacy_key_is_set_only_for_rule34_realbooru_and_e621()
    {
        var withLegacyKey = ProviderCatalog.All
            .Where(d => d.Has(ProviderCapabilities.LegacyKey))
            .Select(d => d.Key)
            .ToArray();

        Assert.Equal(LegacyKeyProviders.OrderBy(k => k), withLegacyKey.OrderBy(k => k));
    }

    [Fact]
    public void Character_tag_search_matches_the_configured_set()
    {
        Assert.All(ProviderCatalog.All, d =>
            Assert.Equal(
                CharacterTagProviders.Contains(d.Key),
                d.Has(ProviderCapabilities.CharacterTagSearch)));
    }

    [Fact]
    public void RequiresAuth_is_set_only_for_gelbooru()
    {
        var withAuth = ProviderCatalog.All
            .Where(d => d.Policy.RequiresAuth)
            .Select(d => d.Key)
            .ToArray();

        Assert.Equal([ProviderKeys.Gelbooru], withAuth);
    }

    [Fact]
    public void All_entries_fetch_media_through_matoi_in_p0()
    {
        Assert.All(ProviderCatalog.All, d => Assert.Equal(MediaFetchMode.Matoi, d.Policy.MediaMode));
    }

    [Fact]
    public void Media_host_allowlist_is_empty_while_matoi_serves_media()
    {
        Assert.All(ProviderCatalog.All, d => Assert.Empty(d.Policy.MediaHostAllowlist));
    }

    [Fact]
    public void Find_returns_the_entry_for_each_key()
    {
        Assert.All(ProviderCatalog.All, d => Assert.Same(d, ProviderCatalog.Find(d.Key)));
    }

    [Fact]
    public void Find_returns_null_for_unknown_key()
    {
        Assert.Null(ProviderCatalog.Find("nope"));
    }
}
