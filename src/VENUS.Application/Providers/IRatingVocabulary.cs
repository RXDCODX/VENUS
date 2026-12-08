using VENUS.Domain.Enums;

namespace VENUS.Application.Providers;

/// <summary>Maps a provider's raw rating string onto the shared <see cref="ImageRating"/> scale.</summary>
public interface IRatingVocabulary
{
    ImageRating Normalize(string? raw);
}
