using System.Text.Json;
using VENUS.Application.Providers;
using VENUS.Domain.Entities;
using VENUS.Domain.Enums;
using NodaTime;

namespace VENUS.Infrastructure.Providers;

/// <summary>Translates a provider-neutral <see cref="ProviderPost"/> into a persisted <see cref="PostCandidate"/>.</summary>
public static class ProviderPostMapper
{
    /// <summary>
    /// Returns <c>null</c> when the post carries no external id, because that id is what candidate dedup keys on.
    /// </summary>
    public static PostCandidate? ToCandidate(ProviderPost post, Instant seenAt)
    {
        if (string.IsNullOrWhiteSpace(post.ExternalId)) return null;

        return new PostCandidate
        {
            Id = Guid.NewGuid(),
            ProviderKey = post.ProviderKey,
            ExternalPostId = post.ExternalId,
            FileUrl = post.FileUri?.ToString(),
            // MatoiFileUrl stays null: the adapter already resolved the fetchable URL into FileUri.
            MatoiFileUrl = null,
            PreviewUrl = post.PreviewUri?.ToString(),
            SampleUrl = post.SampleUri?.ToString(),
            SourceUrl = (post.SourceUri ?? post.PostUri)?.ToString(),
            FileName = post.FileName,
            RatingRaw = post.RatingRaw,
            RatingNormalized = post.Rating,
            Score = post.Score,
            Tags = post.Tags.ToList(),
            Status = CandidateStatus.Ready,
            FirstSeenAt = seenAt,
            LastSeenAt = seenAt,
            MetadataJson = JsonSerializer.Serialize(new { link = post.PostUri?.ToString() })
        };
    }
}
