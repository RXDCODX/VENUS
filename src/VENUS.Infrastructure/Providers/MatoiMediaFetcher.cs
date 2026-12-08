using VENUS.Application.Matoi;
using VENUS.Application.Providers;

namespace VENUS.Infrastructure.Providers;

/// <summary>Fetches media through Matoi, which applies its own origin and size rules.</summary>
public sealed class MatoiMediaFetcher : IMediaFetcher
{
    private readonly IMatoiClient _matoi;

    public MatoiMediaFetcher(IMatoiClient matoi)
    {
        _matoi = matoi;
    }

    public Task<MediaStreamResult> OpenAsync(Uri uri, MediaLimits limits, CancellationToken ct = default)
        => _matoi.OpenMediaAsync(uri, limits.MaxBytes, ct);
}
