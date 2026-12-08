using VENUS.Application.Matoi;

namespace VENUS.Application.Providers;

/// <summary>Fetches raw media bytes, enforcing size and content-type limits before handing anything back.</summary>
public interface IMediaFetcher
{
    Task<MediaStreamResult> OpenAsync(Uri uri, MediaLimits limits, CancellationToken ct = default);
}
