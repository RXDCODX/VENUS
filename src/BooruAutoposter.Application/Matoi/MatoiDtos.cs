using System.Text.Json.Serialization;
using Venera.Domain.Enums;

namespace Venera.Application.Matoi;

public sealed class MatoiPostsResponse
{
    [JsonPropertyName("success")] public bool Success { get; set; }
    [JsonPropertyName("provider")] public string? Provider { get; set; }
    [JsonPropertyName("count")] public int Count { get; set; }
    [JsonPropertyName("posts")] public List<MatoiPostDto> Posts { get; set; } = [];
    [JsonPropertyName("data")] public List<MatoiPostDto>? Data { get; set; } // some versions use data
    [JsonPropertyName("message")] public string? Message { get; set; }
}

public sealed class MatoiPostDto
{
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("file_url")] public string? FileUrl { get; set; }
    [JsonPropertyName("preview_url")] public string? PreviewUrl { get; set; }
    [JsonPropertyName("sample_url")] public string? SampleUrl { get; set; }
    [JsonPropertyName("matoi_file_url")] public string? MatoiFileUrl { get; set; }
    [JsonPropertyName("matoi_preview_url")] public string? MatoiPreviewUrl { get; set; }
    [JsonPropertyName("matoi_sample_url")] public string? MatoiSampleUrl { get; set; }
    [JsonPropertyName("rating")] public string? Rating { get; set; }
    [JsonPropertyName("score")] public int? Score { get; set; }
    [JsonPropertyName("source")] public string? Source { get; set; }
    [JsonPropertyName("image")] public string? Image { get; set; }
    [JsonPropertyName("tags")] public List<string>? Tags { get; set; }
    [JsonPropertyName("tags_string")] public string? TagsString { get; set; }
    [JsonPropertyName("link")] public string? Link { get; set; }

    public List<string> NormalizedTags()
    {
        if (Tags is { Count: > 0 }) return Tags;
        if (!string.IsNullOrWhiteSpace(TagsString))
            return TagsString.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        return [];
    }
}

public sealed record MatoiSearchResult(
    MatoiSearchState State,
    string ProviderKey,
    IReadOnlyList<MatoiPostDto> Posts,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    int? RetryAfterSeconds = null)
{
    public static MatoiSearchResult Success(string provider, IReadOnlyList<MatoiPostDto> posts)
        => new(MatoiSearchState.Success, provider, posts);
    public static MatoiSearchResult Empty(string provider)
        => new(MatoiSearchState.Empty, provider, []);
    public static MatoiSearchResult Fail(MatoiSearchState state, string provider, string? code, string? message, int? retryAfter = null)
        => new(state, provider, [], code, message, retryAfter);
}
