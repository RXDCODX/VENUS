using System.Net.Http.Headers;
using System.Text.Json;
using VENUS.Application.Telegram;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace VENUS.Infrastructure.Telegram;

public sealed class TelegramClient : ITelegramClient
{
    private readonly HttpClient _http;
    private readonly ILogger<TelegramClient> _logger;
    private readonly TelegramOptions _options;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public TelegramClient(HttpClient http, IOptions<TelegramOptions> options, ILogger<TelegramClient> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
        _http.BaseAddress ??= new Uri("https://api.telegram.org/");
    }

    private string Token => _options.BotToken?.Trim() ?? string.Empty;
    private string BotPath(string method) => $"/bot{Token}/{method}";

    public async Task<TelegramChatInfo?> GetChatAsync(string chatId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(Token)) return null;
        try
        {
            using var resp = await _http.GetAsync(BotPath($"getChat?chat_id={Uri.EscapeDataString(chatId)}"), ct);
            if (!resp.IsSuccessStatusCode) return null;
            var json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("ok", out var ok) || !ok.GetBoolean()) return null;
            var r = doc.RootElement.GetProperty("result");
            return new TelegramChatInfo(
                r.TryGetProperty("id", out var id) ? id.ToString() : chatId,
                r.TryGetProperty("title", out var t) ? t.GetString() : r.TryGetProperty("username", out var u) ? u.GetString() : null,
                r.TryGetProperty("username", out var un) ? un.GetString() : null,
                r.TryGetProperty("type", out var ty) ? ty.GetString() : null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Telegram getChat failed");
            return null;
        }
    }

    public async Task<TelegramMemberInfo?> GetMyChatMemberAsync(string chatId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(Token)) return null;
        try
        {
            // First get bot id via getMe (could be cached; simple approach)
            using var meResp = await _http.GetAsync(BotPath("getMe"), ct);
            if (!meResp.IsSuccessStatusCode) return null;
            var meJson = await meResp.Content.ReadAsStringAsync(ct);
            using var meDoc = JsonDocument.Parse(meJson);
            if (!meDoc.RootElement.TryGetProperty("ok", out var meOk) || !meOk.GetBoolean()) return null;
            var botId = meDoc.RootElement.GetProperty("result").GetProperty("id").GetInt64();

            using var resp = await _http.GetAsync(BotPath($"getChatMember?chat_id={Uri.EscapeDataString(chatId)}&user_id={botId}"), ct);
            if (!resp.IsSuccessStatusCode) return null;
            var json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("ok", out var ok) || !ok.GetBoolean()) return null;
            var r = doc.RootElement.GetProperty("result");
            var status = r.TryGetProperty("status", out var st) ? st.GetString() ?? "" : "";
            var canPost = r.TryGetProperty("can_post_messages", out var cp) && cp.ValueKind == JsonValueKind.True;
            if (status is "creator") canPost = true;
            return new TelegramMemberInfo(status, canPost);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Telegram getMyChatMember failed");
            return null;
        }
    }

    public async Task<TelegramSendResult> SendPhotoAsync(string chatId, Stream photo, string fileName, string? caption, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(Token))
            return new TelegramSendResult(false, null, new TelegramErrorInfo(TelegramErrorCategory.InvalidToken, null, "no_token", "Bot token not configured", null, false));

        try
        {
            using var content = new MultipartFormDataContent();
            content.Add(new StringContent(chatId), "chat_id");
            if (!string.IsNullOrWhiteSpace(caption))
                content.Add(new StringContent(caption), "caption");
            var streamContent = new StreamContent(photo);
            streamContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            content.Add(streamContent, "photo", string.IsNullOrWhiteSpace(fileName) ? "image.jpg" : fileName);

            using var request = new HttpRequestMessage(HttpMethod.Post, BotPath("sendPhoto")) { Content = content };
            using var resp = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);

            if (resp.IsSuccessStatusCode)
            {
                try
                {
                    using var doc = JsonDocument.Parse(body);
                    if (doc.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean() &&
                        doc.RootElement.TryGetProperty("result", out var r) &&
                        r.TryGetProperty("message_id", out var mid))
                    {
                        return new TelegramSendResult(true, mid.ToString(), null);
                    }
                }
                catch { }
                return new TelegramSendResult(true, null, null);
            }

            var err = ClassifyError(resp, body);
            return new TelegramSendResult(false, null, err);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            // Read timeout after request started - delivery unknown
            _logger.LogWarning(ex, "Telegram sendPhoto timeout (possible delivery)");
            return new TelegramSendResult(false, null, new TelegramErrorInfo(TelegramErrorCategory.UnknownDelivery, null, "timeout", "Timeout after send started", null, false));
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Telegram sendPhoto network error before send");
            return new TelegramSendResult(false, null, new TelegramErrorInfo(TelegramErrorCategory.NetworkBeforeSend, null, "network", ex.Message, null, true));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Telegram sendPhoto unexpected error");
            return new TelegramSendResult(false, null, new TelegramErrorInfo(TelegramErrorCategory.Temporary, null, "error", ex.Message, null, true));
        }
    }

    private static TelegramErrorInfo ClassifyError(HttpResponseMessage resp, string body)
    {
        var status = (int)resp.StatusCode;
        string? desc = null; int? retryAfter = null; string? code = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("description", out var d)) desc = d.GetString();
            if (doc.RootElement.TryGetProperty("error_code", out var ec)) code = ec.ToString();
            if (doc.RootElement.TryGetProperty("parameters", out var p) && p.TryGetProperty("retry_after", out var ra)) retryAfter = ra.GetInt32();
        }
        catch { }

        if (status == 429)
            return new TelegramErrorInfo(TelegramErrorCategory.RateLimit, status, code ?? "429", desc, retryAfter, true);
        if (status == 401)
            return new TelegramErrorInfo(TelegramErrorCategory.InvalidToken, status, code, desc, null, false);
        if (status >= 500)
            return new TelegramErrorInfo(TelegramErrorCategory.Temporary, status, code, desc, null, true);

        var dlow = (desc ?? "").ToLowerInvariant();
        if (dlow.Contains("not enough rights") || dlow.Contains("have no rights") || dlow.Contains("need administrator")
            || dlow.Contains("not a member") || dlow.Contains("chat_write_forbidden") || dlow.Contains("chat_admin_required"))
            return new TelegramErrorInfo(TelegramErrorCategory.NoRights, status, code, desc, null, false);
        if (dlow.Contains("chat not found") || dlow.Contains("chat_id is empty") || dlow.Contains("peer_id_invalid")
            || dlow.Contains("bot was blocked") || dlow.Contains("channel_private"))
            return new TelegramErrorInfo(TelegramErrorCategory.InvalidChat, status, code, desc, null, false);
        if (dlow.Contains("wrong type") || dlow.Contains("wrong file") || dlow.Contains("photo_invalid") || dlow.Contains("too big"))
            return new TelegramErrorInfo(TelegramErrorCategory.BadMedia, status, code, desc, null, false);
        if (status >= 400)
            return new TelegramErrorInfo(TelegramErrorCategory.Permanent, status, code, desc, null, false);

        return new TelegramErrorInfo(TelegramErrorCategory.Temporary, status, code, desc, null, true);
    }
}
