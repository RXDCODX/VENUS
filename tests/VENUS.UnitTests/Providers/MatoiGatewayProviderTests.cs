using VENUS.Application.Matoi;
using VENUS.Application.Providers;
using VENUS.Domain.Enums;
using VENUS.Infrastructure.Providers;

namespace VENUS.UnitTests.Providers;

public sealed class MatoiGatewayProviderTests
{
    [Theory]
    [InlineData(ProviderKeys.Gelbooru, "s", ImageRating.Sensitive)]
    [InlineData(ProviderKeys.Safebooru, "s", ImageRating.General)]
    [InlineData(ProviderKeys.Danbooru, "e", ImageRating.Explicit)]
    public async Task Catalog_rating_vocabulary_is_used_by_the_registered_adapter(
        string providerKey,
        string rating,
        ImageRating expected)
    {
        var (registry, _) = CreateRegistry(SinglePost(rating));

        var result = await registry.Get(providerKey).SearchAsync(Query());

        var post = Assert.Single(result.Posts);
        Assert.Equal(expected, post.Rating);
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData("page:7", 7)]
    [InlineData("мусор", 1)]
    public async Task Cursor_is_translated_to_a_page_number(string? cursor, int expectedPage)
    {
        var (registry, stub) = CreateRegistry(SinglePost("g"));

        await registry.Get(ProviderKeys.Danbooru).SearchAsync(Query(cursor));

        Assert.Equal(expectedPage, stub.LastPage);
    }

    [Fact]
    public async Task Empty_upstream_result_maps_to_empty_search_state()
    {
        var (registry, _) = CreateRegistry(MatoiSearchResult.Empty(ProviderKeys.Danbooru));

        var result = await registry.Get(ProviderKeys.Danbooru).SearchAsync(Query());

        Assert.Equal(ProviderSearchState.Empty, result.State);
        Assert.Empty(result.Posts);
    }

    [Fact]
    public async Task Post_with_non_absolute_file_url_is_kept_without_file_uri()
    {
        var (registry, _) = CreateRegistry(MatoiSearchResult.Success(ProviderKeys.Danbooru,
        [
            new MatoiPostDto { Id = "42", FileUrl = "images/42.jpg", Rating = "g" }
        ]));

        var result = await registry.Get(ProviderKeys.Danbooru).SearchAsync(Query());

        var post = Assert.Single(result.Posts);
        Assert.Equal("42", post.ExternalId);
        Assert.Null(post.FileUri);
    }

    private static ProviderQuery Query(string? cursor = "page:1")
        => new(["tag"], 20, cursor, false);

    private static MatoiSearchResult SinglePost(string rating)
        => MatoiSearchResult.Success(ProviderKeys.Danbooru,
        [
            new MatoiPostDto
            {
                Id = "1",
                FileUrl = "https://matoi.test/file/1.jpg",
                Rating = rating,
                Tags = ["tag"]
            }
        ]);

    private static (ProviderRegistry Registry, StubMatoiClient Stub) CreateRegistry(MatoiSearchResult result)
    {
        var matoi = new StubMatoiClient(result);
        return (new ProviderRegistry(matoi, new MatoiMediaFetcher(matoi)), matoi);
    }

    private sealed class StubMatoiClient : IMatoiClient
    {
        private readonly MatoiSearchResult _result;

        public StubMatoiClient(MatoiSearchResult result) => _result = result;

        public int? LastPage { get; private set; }

        public Task<MatoiSearchResult> SearchPostsAsync(
            string provider,
            string tags,
            int limit,
            int page,
            bool shuffle,
            CancellationToken ct = default)
        {
            LastPage = page;
            return Task.FromResult(_result);
        }

        public Task<List<string>> CompleteTagsAsync(string provider, string partialTag, CancellationToken ct = default)
            => Task.FromResult(new List<string>());

        public Task<MediaStreamResult> OpenMediaAsync(Uri uri, long maxBytes, CancellationToken ct = default)
            => Task.FromResult(new MediaStreamResult(false, null, null, null, "stub", "stub"));
    }
}
