using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Venera.Application.Matoi;
using Venera.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Venera.Infrastructure.Matoi;

public sealed class MatoiClient : IMatoiClient
{
    private readonly HttpClient _http;
    private readonly ILogger<MatoiClient> _logger;
    private readonly MatoiOptions _options;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public MatoiClient(HttpClient http, IOptions<MatoiOptions> options, ILogger<MatoiClient> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
        if (!string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            _http.DefaultRequestHeaders.TryAddWithoutValidation("X-API-Key", _options.ApiKey);
            _http.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", $"Bearer {_options.ApiKey}");
        }
    }

    public async Task<MatoiSearchResult> SearchPostsAsync(string provider, string tags, int limit, int page, bool shuffle, CancellationToken ct = default)
    {
        try
        {
            var url = $"/api/{Uri.EscapeDataString(provider)}/posts?tags={Uri.EscapeDataString(tags)}&limit={limit}&page={page}&shuffle={shuffle.ToString().ToLowerInvariant()}";
            using var response = await _http.GetAsync(url, ct);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return MatoiSearchResult.Empty(provider);

            if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
                return MatoiSearchResult.Fail(MatoiSearchState.Unauthorized, provider, ((int)response.StatusCode).ToString(), "Matoi unauthorized");

            if (response.StatusCode == (HttpStatusCode)429)
            {
                var ra = TryParseRetryAfter(response);
                return MatoiSearchResult.Fail(MatoiSearchState.RateLimited, provider, "429", "Rate limited", ra);
            }

            if (!response.IsSuccessStatusCode)
            {
                var body = await SafeReadStringAsync(response, ct);
                var state = (int)response.StatusCode >= 500 ? MatoiSearchState.UpstreamError : MatoiSearchState.InvalidResponse;
                _logger.LogWarning("Matoi search failed. provider={Provider} status={Status} body={Body}", provider, (int)response.StatusCode, Truncate(body, 300));
                return MatoiSearchResult.Fail(state, provider, ((int)response.StatusCode).ToString(), $"HTTP {(int)response.StatusCode}");
            }

            var content = await response.Content.ReadAsStringAsync(ct);
            MatoiPostsResponse? parsed;
            try
            {
                parsed = JsonSerializer.Deserialize<MatoiPostsResponse>(content, JsonOptions);
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Matoi invalid JSON. provider={Provider}", provider);
                return MatoiSearchResult.Fail(MatoiSearchState.InvalidResponse, provider, "invalid_json", "Invalid JSON response");
            }

            var posts = parsed?.Posts ?? parsed?.Data ?? [];
            if (posts.Count == 0) return MatoiSearchResult.Empty(provider);
            return MatoiSearchResult.Success(provider, posts);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Matoi timeout. provider={Provider}", provider);
            return MatoiSearchResult.Fail(MatoiSearchState.Timeout, provider, "timeout", "Request timed out");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Matoi unavailable. provider={Provider}", provider);
            return MatoiSearchResult.Fail(MatoiSearchState.GatewayUnavailable, provider, "unavailable", ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Matoi unexpected error. provider={Provider}", provider);
            return MatoiSearchResult.Fail(MatoiSearchState.GatewayUnavailable, provider, "error", ex.Message);
        }
    }

    public async Task<List<string>> CompleteTagsAsync(string provider, string partialTag, CancellationToken ct = default)
    {
        try
        {
            var url = $"/api/{Uri.EscapeDataString(provider)}/query_completion?tags={Uri.EscapeDataString(partialTag)}";
            using var response = await _http.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode) return [];
            var content = await response.Content.ReadAsStringAsync(ct);
            // Try common shapes: ["tag1",...] or {"tags":[...]} or {"data":[...]}
            try
            {
                var list = JsonSerializer.Deserialize<List<string>>(content, JsonOptions);
                if (list != null) return list;
            }
            catch { }
            try
            {
                using var doc = JsonDocument.Parse(content);
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in new[] { "tags", "data", "suggestions", "results" })
                    {
                        if (doc.RootElement.TryGetProperty(prop, out var arr) && arr.ValueKind == JsonValueKind.Array)
                        {
                            return arr.EnumerateArray()
                                .Select(e => e.ValueKind == JsonValueKind.String ? e.GetString() : e.TryGetProperty("name", out var n) ? n.GetString() : null)
                                .Where(s => !string.IsNullOrWhiteSpace(s))
                                .Select(s => s!)
                                .ToList();
                        }
                    }
                }
            }
            catch { }
            return [];
        }
        catch
        {
            return [];
        }
    }

    public async Task<MediaStreamResult> OpenMediaAsync(Uri uri, long maxBytes, CancellationToken ct = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
            {
                response.Dispose();
                return new MediaStreamResult(false, null, null, null, ((int)response.StatusCode).ToString(), "HTTP error");
            }
            var len = response.Content.Headers.ContentLength;
            if (len.HasValue && len.Value > maxBytes)
            {
                response.Dispose();
                return new MediaStreamResult(false, null, null, len, "too_large", "Content too large");
            }
            var stream = await response.Content.ReadAsStreamAsync(ct);
            var contentType = response.Content.Headers.ContentType?.MediaType;
            return new MediaStreamResult(true, stream, contentType, len);
        }
        catch (Exception ex)
        {
            return new MediaStreamResult(false, null, null, null, "error", ex.Message);
        }
    }

    private static int? TryParseRetryAfter(HttpResponseMessage response)
    {
        if (response.Headers.RetryAfter?.Delta != null)
            return (int)Math.Ceiling(response.Headers.RetryAfter.Delta.Value.TotalSeconds);
        if (response.Headers.RetryAfter?.Date != null)
            return (int)Math.Max(0, Math.Ceiling((response.Headers.RetryAfter.Date.Value - DateTimeOffset.UtcNow).TotalSeconds));
        return null;
    }

    private static async Task<string> SafeReadStringAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try { return await response.Content.ReadAsStringAsync(ct); } catch { return ""; }
    }

    private static string Truncate(string? s, int max) => string.IsNullOrEmpty(s) ? "" : (s.Length <= max ? s : s[..max]);
}
