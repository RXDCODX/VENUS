using VENUS.Domain.Enums;

namespace VENUS.Application.Providers;

/// <summary>One post normalized to provider-neutral shape.</summary>
public sealed record ProviderPost(
    string ProviderKey,
    string ExternalId,
    Uri? FileUri,
    Uri? PreviewUri,
    Uri? SampleUri,
    Uri? SourceUri,
    Uri? PostUri,
    string? FileName,
    string? RatingRaw,
    ImageRating Rating,
    int? Score,
    IReadOnlyList<string> Tags,
    string? ContentHash,
    string? MimeHint);
