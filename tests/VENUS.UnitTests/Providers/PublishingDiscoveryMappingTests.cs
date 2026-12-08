using System.Text.Json;
using VENUS.Application.Providers;
using VENUS.Domain.Enums;
using VENUS.Infrastructure.Providers;
using NodaTime;

namespace VENUS.UnitTests.Providers;

/// <summary>Guards the discovery mapping: a provider-neutral post must land in the candidate unchanged.</summary>
public sealed class PublishingDiscoveryMappingTests
{
    private static readonly Instant SeenAt = Instant.FromUtc(2026, 1, 2, 3, 4, 5);

    private static ProviderPost NewPost(
        string externalId = "42",
        Uri? fileUri = null,
        Uri? previewUri = null,
        Uri? sampleUri = null,
        Uri? sourceUri = null,
        Uri? postUri = null)
        => new(
            ProviderKey: ProviderKeys.Danbooru,
            ExternalId: externalId,
            FileUri: fileUri,
            PreviewUri: previewUri,
            SampleUri: sampleUri,
            SourceUri: sourceUri,
            PostUri: postUri,
            FileName: "image.jpg",
            RatingRaw: "s",
            Rating: ImageRating.Sensitive,
            Score: 17,
            Tags: ["blue_hair", "solo"],
            ContentHash: "hash",
            MimeHint: "image/jpeg");

    [Fact]
    public void ToCandidate_copies_every_field()
    {
        var post = NewPost(
            fileUri: new Uri("https://matoi.test/file/42.jpg"),
            previewUri: new Uri("https://matoi.test/preview/42.jpg"),
            sampleUri: new Uri("https://matoi.test/sample/42.jpg"),
            sourceUri: new Uri("https://source.test/42"),
            postUri: new Uri("https://post.test/42"));

        var candidate = ProviderPostMapper.ToCandidate(post, SeenAt);

        Assert.NotNull(candidate);
        Assert.NotEqual(Guid.Empty, candidate!.Id);
        Assert.Equal(post.ProviderKey, candidate.ProviderKey);
        Assert.Equal(post.ExternalId, candidate.ExternalPostId);
        Assert.Equal("https://matoi.test/file/42.jpg", candidate.FileUrl);
        Assert.Null(candidate.MatoiFileUrl);
        Assert.Equal("https://matoi.test/preview/42.jpg", candidate.PreviewUrl);
        Assert.Equal("https://matoi.test/sample/42.jpg", candidate.SampleUrl);
        Assert.Equal("https://source.test/42", candidate.SourceUrl);
        Assert.Equal(post.FileName, candidate.FileName);
        Assert.Equal(post.RatingRaw, candidate.RatingRaw);
        Assert.Equal(post.Rating, candidate.RatingNormalized);
        Assert.Equal(post.Score, candidate.Score);
        Assert.Equal(post.Tags, candidate.Tags);
        Assert.Equal(CandidateStatus.Ready, candidate.Status);
        Assert.Equal(SeenAt, candidate.FirstSeenAt);
        Assert.Equal(SeenAt, candidate.LastSeenAt);
        Assert.Equal(JsonSerializer.Serialize(new { link = "https://post.test/42" }), candidate.MetadataJson);
    }

    [Fact]
    public void ToCandidate_tolerates_missing_uris()
    {
        var candidate = ProviderPostMapper.ToCandidate(NewPost(), SeenAt);

        Assert.NotNull(candidate);
        Assert.Null(candidate!.FileUrl);
        Assert.Null(candidate.PreviewUrl);
        Assert.Null(candidate.SampleUrl);
        Assert.Null(candidate.SourceUrl);
        Assert.Equal(JsonSerializer.Serialize(new { link = (string?)null }), candidate.MetadataJson);
    }

    [Fact]
    public void ToCandidate_prefers_source_uri_for_source_url()
    {
        var post = NewPost(
            sourceUri: new Uri("https://source.test/post"),
            postUri: new Uri("https://post.test/7"));

        var candidate = ProviderPostMapper.ToCandidate(post, SeenAt);

        Assert.Equal("https://source.test/post", candidate!.SourceUrl);
    }

    [Fact]
    public void ToCandidate_falls_back_to_post_uri_for_source_url()
    {
        var post = NewPost(postUri: new Uri("https://post.test/7"));

        var candidate = ProviderPostMapper.ToCandidate(post, SeenAt);

        Assert.Equal("https://post.test/7", candidate!.SourceUrl);
    }

    [Fact]
    public void ToCandidate_returns_null_without_external_id()
    {
        Assert.Null(ProviderPostMapper.ToCandidate(NewPost(externalId: " "), SeenAt));
    }

    [Fact]
    public void ToCandidate_does_not_alias_the_provider_tag_list()
    {
        var post = NewPost();

        var candidate = ProviderPostMapper.ToCandidate(post, SeenAt);

        Assert.NotSame(post.Tags, candidate!.Tags);
        Assert.Equal(post.Tags, candidate.Tags);
    }
}
