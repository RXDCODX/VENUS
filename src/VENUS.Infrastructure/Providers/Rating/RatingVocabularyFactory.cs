using VENUS.Application.Providers;

namespace VENUS.Infrastructure.Providers.Rating;

/// <summary>Picks the rating vocabulary that matches a provider's historical rating semantics.</summary>
public static class RatingVocabularyFactory
{
    public static IRatingVocabulary Create(ProviderDescriptor descriptor)
    {
        // Preservation of pre-refactor behaviour: ConfigService treated a bare "s" as sensitive only for
        // Gelbooru (it reports "s" for sensitive), while all other providers used "s" as shorthand for general.
        var sensitiveWhenSingleS = string.Equals(descriptor.Key, ProviderKeys.Gelbooru, StringComparison.OrdinalIgnoreCase);
        return new StandardRatingVocabulary(sensitiveWhenSingleS);
    }
}
