namespace VENUS.Application.Providers;

/// <summary>Optional behaviours an adapter may support; query shaping is done only for flags it sets.</summary>
[Flags]
public enum ProviderCapabilities
{
    None = 0,
    TagSearch = 1,
    CharacterTagSearch = 2,
    RatingFilter = 4,
    TagCompletion = 8,
    ScoreOrdering = 16,
    RandomOrder = 32,
    OpaqueCursor = 64,
    ReturnsTags = 128,
    RequiresApiKey = 256,
    LegacyKey = 512
}
