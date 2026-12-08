using VENUS.Application.Providers;
using VENUS.Domain.Enums;

namespace VENUS.Infrastructure.Providers.Rating;

/// <summary>
/// The shared booru rating vocabulary. This mirrors the previous <c>ConfigService.NormalizeRating</c> switch
/// exactly so a provider migration cannot change which posts are considered allowed.
/// </summary>
public sealed class StandardRatingVocabulary : IRatingVocabulary
{
    private readonly bool _sensitiveWhenSingleS;

    /// <param name="sensitiveWhenSingleS">
    /// When true, a bare "s" means <see cref="ImageRating.Sensitive"/> instead of <see cref="ImageRating.General"/>.
    /// Gelbooru uses that convention; every other provider treats "s" as an alias of "safe".
    /// </param>
    public StandardRatingVocabulary(bool sensitiveWhenSingleS = false)
    {
        _sensitiveWhenSingleS = sensitiveWhenSingleS;
    }

    public ImageRating Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return ImageRating.Unknown;

        var rating = raw.Trim().ToLowerInvariant();
        return rating switch
        {
            "g" or "general" or "safe" or "s" =>
                _sensitiveWhenSingleS && rating == "s" ? ImageRating.Sensitive : ImageRating.General,
            "sensitive" => ImageRating.Sensitive,
            "q" or "questionable" => ImageRating.Questionable,
            "e" or "explicit" => ImageRating.Explicit,
            _ => ImageRating.Unknown
        };
    }
}
