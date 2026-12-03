using Venera.Domain.Enums;
using NodaTime;

namespace Venera.Domain.Entities;

public class PostCandidate
{
    public Guid Id { get; set; }
    public string ProviderKey { get; set; } = string.Empty;
    public string ExternalPostId { get; set; } = string.Empty;

    public string? FileUrl { get; set; }
    public string? PreviewUrl { get; set; }
    public string? SampleUrl { get; set; }
    public string? MatoiFileUrl { get; set; }
    public string? SourceUrl { get; set; }
    public string? FileName { get; set; }

    public string? RatingRaw { get; set; }
    public ImageRating RatingNormalized { get; set; } = ImageRating.Unknown;
    public int? Score { get; set; }
    public List<string> Tags { get; set; } = [];

    public CandidateStatus Status { get; set; } = CandidateStatus.Discovered;
    public Instant FirstSeenAt { get; set; }
    public Instant LastSeenAt { get; set; }
    public string? MetadataJson { get; set; }

    public List<Publication> Publications { get; set; } = [];
}
