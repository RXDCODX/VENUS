using System.Globalization;
using VENUS.Application.Matoi;
using VENUS.Application.Providers;
using VENUS.Domain.Enums;

namespace VENUS.Infrastructure.Providers;

/// <summary>Adapter that serves a provider through the Matoi gateway, which owns the upstream API details.</summary>
public sealed class MatoiGatewayProvider : IImageProvider
{
    private const string PagePrefix = "page:";

    private readonly IMatoiClient _matoi;
    private readonly IMediaFetcher _media;
    private readonly IRatingVocabulary _vocabulary;

    public MatoiGatewayProvider(
        ProviderDescriptor descriptor,
        IMatoiClient matoi,
        IMediaFetcher media,
        IRatingVocabulary vocabulary)
    {
        Descriptor = descriptor;
        _matoi = matoi;
        _media = media;
        _vocabulary = vocabulary;
    }

    public ProviderDescriptor Descriptor { get; }

    public async Task<ProviderSearchResult> SearchAsync(ProviderQuery query, CancellationToken ct = default)
    {
        var tags = string.Join(' ', query.Tags);
        var page = ParsePage(query.Cursor);

        var result = await _matoi.SearchPostsAsync(Descriptor.Key, tags, query.Limit, page, query.Randomize, ct);

        var state = MapState(result.State);
        if (state is not (ProviderSearchState.Success or ProviderSearchState.Empty))
        {
            return ProviderSearchResult.Fail(
                state,
                Descriptor.Key,
                result.ErrorCode,
                result.ErrorMessage,
                result.RetryAfterSeconds);
        }

        if (state == ProviderSearchState.Empty || result.Posts.Count == 0)
            return ProviderSearchResult.Empty(Descriptor.Key);

        var posts = new List<ProviderPost>(result.Posts.Count);
        foreach (var dto in result.Posts)
        {
            var mapped = MapPost(dto);
            if (mapped is not null) posts.Add(mapped);
        }

        return posts.Count == 0
            ? ProviderSearchResult.Empty(Descriptor.Key)
            : ProviderSearchResult.Success(Descriptor.Key, posts);
    }

    public async Task<IReadOnlyList<string>> CompleteTagsAsync(string partialTag, CancellationToken ct = default)
    {
        try
        {
            var tags = await _matoi.CompleteTagsAsync(Descriptor.Key, partialTag, ct);
            return tags;
        }
        catch
        {
            return [];
        }
    }

    public Task<MediaStreamResult> OpenMediaAsync(ProviderMediaRef media, MediaLimits limits, CancellationToken ct = default)
    {
        var uri = media.FileUri ?? media.PreviewUri ?? media.SampleUri;
        if (uri is null)
        {
            return Task.FromResult(new MediaStreamResult(
                false,
                null,
                null,
                null,
                "no_media",
                "Post has no media URL"));
        }

        return _media.OpenAsync(uri, limits, ct);
    }

    private ProviderPost? MapPost(MatoiPostDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Id)) return null;

        return new ProviderPost(
            ProviderKey: Descriptor.Key,
            ExternalId: dto.Id,
            // Prefer the Matoi proxy URL: upstream CDNs are often unreachable from our network, while Matoi
            // is the host that actually served the post, so downloads go through it.
            FileUri: TryCreateUri(dto.MatoiFileUrl ?? dto.FileUrl),
            PreviewUri: TryCreateUri(dto.PreviewUrl ?? dto.MatoiPreviewUrl),
            SampleUri: TryCreateUri(dto.SampleUrl ?? dto.MatoiSampleUrl),
            SourceUri: TryCreateUri(dto.Source ?? dto.Link),
            PostUri: TryCreateUri(dto.Link),
            FileName: dto.Image,
            RatingRaw: dto.Rating,
            Rating: _vocabulary.Normalize(dto.Rating),
            Score: dto.Score,
            Tags: dto.NormalizedTags(),
            ContentHash: null,
            MimeHint: null);
    }

    private static Uri? TryCreateUri(string? value)
        => !string.IsNullOrWhiteSpace(value) && Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            ? uri
            : null;

    /// <summary>Reads "page:N"; a missing or malformed cursor falls back to the first page.</summary>
    private static int ParsePage(string? cursor)
    {
        if (string.IsNullOrWhiteSpace(cursor)) return 1;

        var value = cursor.Trim();
        if (!value.StartsWith(PagePrefix, StringComparison.OrdinalIgnoreCase)) return 1;

        var number = value[PagePrefix.Length..].Trim();
        return int.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out var page) && page >= 1
            ? page
            : 1;
    }

    private static ProviderSearchState MapState(MatoiSearchState state) => state switch
    {
        MatoiSearchState.Success => ProviderSearchState.Success,
        MatoiSearchState.Empty => ProviderSearchState.Empty,
        MatoiSearchState.Unauthorized => ProviderSearchState.Unauthorized,
        MatoiSearchState.RateLimited => ProviderSearchState.RateLimited,
        MatoiSearchState.UpstreamError => ProviderSearchState.UpstreamError,
        MatoiSearchState.GatewayUnavailable => ProviderSearchState.Unavailable,
        MatoiSearchState.Timeout => ProviderSearchState.Timeout,
        MatoiSearchState.InvalidResponse => ProviderSearchState.InvalidResponse,
        _ => ProviderSearchState.InvalidResponse
    };
}
