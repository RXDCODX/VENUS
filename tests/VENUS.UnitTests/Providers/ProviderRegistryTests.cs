using VENUS.Application.Matoi;
using VENUS.Application.Providers;
using VENUS.Infrastructure.Providers;

namespace VENUS.UnitTests.Providers;

public sealed class ProviderRegistryTests
{
    private static ProviderRegistry CreateRegistry()
    {
        var matoi = new StubMatoiClient();
        return new ProviderRegistry(matoi, new MatoiMediaFetcher(matoi));
    }

    [Fact]
    public void All_exposes_one_adapter_per_catalog_entry()
    {
        var registry = CreateRegistry();

        Assert.Equal(ProviderCatalog.All.Count, registry.All.Count);
    }

    [Fact]
    public void Get_returns_an_adapter_for_every_catalog_key()
    {
        var registry = CreateRegistry();

        Assert.All(ProviderCatalog.All, descriptor =>
        {
            var provider = registry.Get(descriptor.Key);
            Assert.Same(descriptor, provider.Descriptor);
        });
    }

    [Fact]
    public void Get_throws_key_not_found_for_unknown_key()
    {
        var registry = CreateRegistry();

        var ex = Assert.Throws<KeyNotFoundException>(() => registry.Get("unknown"));
        Assert.Contains("unknown", ex.Message);
    }

    [Fact]
    public void Try_get_returns_false_for_unknown_key()
    {
        var registry = CreateRegistry();

        Assert.False(registry.TryGet("unknown", out _));
    }

    [Fact]
    public void Descriptors_contains_every_catalog_key()
    {
        var registry = CreateRegistry();

        var keys = registry.Descriptors.Select(d => d.Key).ToArray();
        Assert.Equal(ProviderCatalog.All.Select(d => d.Key).OrderBy(k => k), keys.OrderBy(k => k));
    }

    [Fact]
    public void Contains_is_case_insensitive()
    {
        var registry = CreateRegistry();

        Assert.True(registry.Contains(ProviderKeys.Danbooru.ToUpperInvariant()));
    }

    private sealed class StubMatoiClient : IMatoiClient
    {
        public Task<MatoiSearchResult> SearchPostsAsync(
            string provider,
            string tags,
            int limit,
            int page,
            bool shuffle,
            CancellationToken ct = default)
            => Task.FromResult(MatoiSearchResult.Empty(provider));

        public Task<List<string>> CompleteTagsAsync(string provider, string partialTag, CancellationToken ct = default)
            => Task.FromResult(new List<string>());

        public Task<MediaStreamResult> OpenMediaAsync(Uri uri, long maxBytes, CancellationToken ct = default)
            => Task.FromResult(new MediaStreamResult(false, null, null, null, "stub", "stub"));
    }
}
