using VENUS.Application.Providers;
using VENUS.Domain.Enums;
using VENUS.Infrastructure.Providers;
using VENUS.Infrastructure.Providers.Rating;

namespace VENUS.UnitTests.Providers;

public sealed class RatingVocabularyTests
{
    private static readonly string?[] RawRatings =
    [
        null,
        "",
        "g",
        "G ",
        "general",
        "safe",
        "s",
        "sensitive",
        "q",
        "questionable",
        "e",
        "explicit",
        "  S  ",
        "weird"
    ];

    public static TheoryData<string, string?> Cases()
    {
        var data = new TheoryData<string, string?>();
        foreach (var descriptor in ProviderCatalog.All)
        {
            foreach (var raw in RawRatings)
            {
                data.Add(descriptor.Key, raw);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Normalize_matches_the_legacy_config_service_table(string providerKey, string? raw)
    {
        var descriptor = ProviderCatalog.Find(providerKey);
        Assert.NotNull(descriptor);

        var vocabulary = RatingVocabularyFactory.Create(descriptor!);

        Assert.Equal(Expected(providerKey, raw), vocabulary.Normalize(raw));
    }

    [Fact]
    public void Single_s_is_sensitive_only_for_gelbooru()
    {
        Assert.Equal(ImageRating.Sensitive, RatingVocabularyFactory.Create(ProviderCatalog.Find(ProviderKeys.Gelbooru)!).Normalize("s"));
        Assert.Equal(ImageRating.General, RatingVocabularyFactory.Create(ProviderCatalog.Find(ProviderKeys.Danbooru)!).Normalize("s"));
    }

    /// <summary>Independent restatement of the table being preserved.</summary>
    private static ImageRating Expected(string providerKey, string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return ImageRating.Unknown;

        var rating = raw.Trim().ToLowerInvariant();
        return rating switch
        {
            "g" or "general" or "safe" or "s" =>
                string.Equals(providerKey, ProviderKeys.Gelbooru, StringComparison.OrdinalIgnoreCase) && rating == "s"
                    ? ImageRating.Sensitive
                    : ImageRating.General,
            "sensitive" => ImageRating.Sensitive,
            "q" or "questionable" => ImageRating.Questionable,
            "e" or "explicit" => ImageRating.Explicit,
            _ => ImageRating.Unknown
        };
    }
}
