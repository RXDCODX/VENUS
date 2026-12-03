namespace Venera.Application.Matoi;

public interface IMatoiClient
{
    Task<MatoiSearchResult> SearchPostsAsync(string provider, string tags, int limit, int page, bool shuffle, CancellationToken ct = default);
    Task<List<string>> CompleteTagsAsync(string provider, string partialTag, CancellationToken ct = default);
    Task<MediaStreamResult> OpenMediaAsync(Uri uri, long maxBytes, CancellationToken ct = default);
}

public sealed record MediaStreamResult(bool Success, Stream? Stream, string? ContentType, long? ContentLength, string? ErrorCode = null, string? ErrorMessage = null) : IDisposable
{
    public void Dispose() => Stream?.Dispose();
}
