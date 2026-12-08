namespace VENUS.Application.Providers;

/// <summary>Guard rails applied to a single media download.</summary>
public sealed record MediaLimits(long MaxBytes, IReadOnlyCollection<string> AllowedMimeTypes)
{
    private static readonly string[] ImageMimeTypes = ["image/jpeg", "image/png", "image/gif", "image/webp"];

    /// <summary>Default limits for still images: jpeg, png, gif and webp.</summary>
    /// <remarks>
    /// In P0 <c>MatoiMediaFetcher</c> forwards only <see cref="MaxBytes"/>; the MIME filter here starts to apply
    /// once DirectMediaFetcher exists. Do not change the current behaviour.
    /// </remarks>
    public static MediaLimits ImageOnly(long maxBytes) => new(maxBytes, ImageMimeTypes);

    /// <summary>Tolerates parameters such as "image/jpeg; charset=..." and compares case-insensitively.</summary>
    /// <remarks>Not enforced in P0: see <see cref="ImageOnly"/>.</remarks>
    public bool IsAllowed(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType)) return false;

        var separator = contentType.IndexOf(';');
        var mediaType = (separator >= 0 ? contentType[..separator] : contentType).Trim();

        foreach (var allowed in AllowedMimeTypes)
        {
            if (string.Equals(allowed, mediaType, StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }
}
