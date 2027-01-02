using System.Text.RegularExpressions;
using Microsoft.Extensions.Localization;
using VENUS.Application.Providers;
using VENUS.Application.Telegram;
using VENUS.Common.Localization;

namespace VENUS.Application.Localization;

public sealed record StoredErrorDisplay(string? Code, string? Message);

public static class StoredErrorCodes
{
    public const string NoResults = "no_results";
    public const string ProviderNotRegistered = "provider_not_registered";
    public const string RateLimited = "rate_limited";
    public const string Unauthorized = "unauthorized";
    public const string Unsupported = "unsupported";
    public const string UpstreamError = "upstream_error";
    public const string Unavailable = "unavailable";
    public const string Timeout = "timeout";
    public const string InvalidResponse = "invalid_response";
    public const string ProviderError = "provider_error";
    public const string LeaseExpired = "lease_expired";

    public const string TelegramRateLimit = "telegram_rate_limit";
    public const string TelegramTemporary = "telegram_temporary";
    public const string TelegramNetworkBeforeSend = "telegram_network_before_send";
    public const string TelegramUnknownDelivery = "telegram_unknown_delivery";
    public const string TelegramInvalidToken = "telegram_invalid_token";
    public const string TelegramNoRights = "telegram_no_rights";
    public const string TelegramInvalidChat = "telegram_invalid_chat";
    public const string TelegramBadMedia = "telegram_bad_media";
    public const string TelegramPermanent = "telegram_permanent";
    public const string TelegramUnknown = "telegram_unknown";
    public const string PublishingFailed = "publishing_failed";

    public static string ForTelegramCategory(string? category) => category switch
    {
        TelegramErrorCategory.RateLimit => TelegramRateLimit,
        TelegramErrorCategory.Temporary => TelegramTemporary,
        TelegramErrorCategory.NetworkBeforeSend => TelegramNetworkBeforeSend,
        TelegramErrorCategory.UnknownDelivery => TelegramUnknownDelivery,
        TelegramErrorCategory.InvalidToken => TelegramInvalidToken,
        TelegramErrorCategory.NoRights => TelegramNoRights,
        TelegramErrorCategory.InvalidChat => TelegramInvalidChat,
        TelegramErrorCategory.BadMedia => TelegramBadMedia,
        TelegramErrorCategory.Permanent => TelegramPermanent,
        _ => TelegramUnknown
    };

    public static string ForProviderState(ProviderSearchState state) => state switch
    {
        ProviderSearchState.Unsupported => Unsupported,
        ProviderSearchState.Unauthorized => Unauthorized,
        ProviderSearchState.RateLimited => RateLimited,
        ProviderSearchState.UpstreamError => UpstreamError,
        ProviderSearchState.Unavailable => Unavailable,
        ProviderSearchState.Timeout => Timeout,
        ProviderSearchState.InvalidResponse => InvalidResponse,
        _ => ProviderError
    };
}

public static class StoredErrorClassifier
{
    private static readonly string[] KnownCodes =
    [
        StoredErrorCodes.NoResults,
        StoredErrorCodes.ProviderNotRegistered,
        StoredErrorCodes.RateLimited,
        StoredErrorCodes.Unauthorized,
        StoredErrorCodes.Unsupported,
        StoredErrorCodes.UpstreamError,
        StoredErrorCodes.Unavailable,
        StoredErrorCodes.Timeout,
        StoredErrorCodes.InvalidResponse,
        StoredErrorCodes.ProviderError,
        StoredErrorCodes.LeaseExpired,
        StoredErrorCodes.TelegramRateLimit,
        StoredErrorCodes.TelegramTemporary,
        StoredErrorCodes.TelegramNetworkBeforeSend,
        StoredErrorCodes.TelegramUnknownDelivery,
        StoredErrorCodes.TelegramInvalidToken,
        StoredErrorCodes.TelegramNoRights,
        StoredErrorCodes.TelegramInvalidChat,
        StoredErrorCodes.TelegramBadMedia,
        StoredErrorCodes.TelegramPermanent,
        StoredErrorCodes.TelegramUnknown,
        StoredErrorCodes.PublishingFailed
    ];

    private static readonly HashSet<string> KnownCodeSet = new(KnownCodes, StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> TelegramCodeSet = new(
        KnownCodes.Where(c => c.StartsWith("telegram_", StringComparison.Ordinal)),
        StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, string> CodeAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        [StoredErrorCodes.NoResults] = StoredErrorCodes.NoResults,
        [StoredErrorCodes.ProviderNotRegistered] = StoredErrorCodes.ProviderNotRegistered,
        [StoredErrorCodes.RateLimited] = StoredErrorCodes.RateLimited,
        ["provider_rate_limited"] = StoredErrorCodes.RateLimited,
        [StoredErrorCodes.Unauthorized] = StoredErrorCodes.Unauthorized,
        ["provider_unauthorized"] = StoredErrorCodes.Unauthorized,
        [StoredErrorCodes.Unsupported] = StoredErrorCodes.Unsupported,
        [StoredErrorCodes.UpstreamError] = StoredErrorCodes.UpstreamError,
        [StoredErrorCodes.Unavailable] = StoredErrorCodes.Unavailable,
        ["gateway_unavailable"] = StoredErrorCodes.Unavailable,
        [StoredErrorCodes.Timeout] = StoredErrorCodes.Timeout,
        [StoredErrorCodes.InvalidResponse] = StoredErrorCodes.InvalidResponse,
        ["invalid_json"] = StoredErrorCodes.InvalidResponse,
        [StoredErrorCodes.ProviderError] = StoredErrorCodes.ProviderError,
        ["error"] = StoredErrorCodes.ProviderError,
        [StoredErrorCodes.LeaseExpired] = StoredErrorCodes.LeaseExpired,
        [StoredErrorCodes.PublishingFailed] = StoredErrorCodes.PublishingFailed,
        ["failed"] = StoredErrorCodes.PublishingFailed,
        ["no_token"] = StoredErrorCodes.TelegramInvalidToken,
        ["no_url"] = StoredErrorCodes.TelegramBadMedia,
        ["bad_url"] = StoredErrorCodes.TelegramBadMedia,
        ["too_large"] = StoredErrorCodes.TelegramBadMedia,
        ["no_media"] = StoredErrorCodes.TelegramBadMedia,
        ["network"] = StoredErrorCodes.TelegramNetworkBeforeSend,
        ["exception"] = StoredErrorCodes.TelegramTemporary
    };

    private static readonly HashSet<string> KnownFixedMessages = new(StringComparer.OrdinalIgnoreCase)
    {
        "No suitable posts found in this cycle",
        "Provider key is not registered in the provider catalog",
        "Lease expired while sending; delivery outcome unknown",
        "Failed",
        "No file URL",
        "Invalid file URL",
        "Failed to download media",
        "Timeout after send started",
        "Bot token not configured",
        "Matoi unauthorized",
        "Rate limited",
        "Request timed out",
        "Invalid JSON response",
        "Unauthorized",
        "Content too large",
        "HTTP error",
        "Post has no media URL",
        "Bad Request: chat not found",
        "Chat not found",
        "Forbidden: bot is not a member of the channel chat",
        "Forbidden: bot was blocked by the user",
        "Not enough rights to send photos to the chat",
        "Have no rights to send a message",
        "Need administrator rights in the channel chat",
        "Wrong file identifier/http url specified",
        "Wrong type of the web page content",
        "photo_invalid_dimensions",
        "photo_invalid_size",
        "File is too big",
        "Internal Server Error",
        "Bad Gateway",
        "Service Unavailable",
        "Gateway Timeout",
        "stub"
    };

    public static string? Classify(string? code, string? message)
    {
        var trimmedCode = code?.Trim();
        var trimmedMessage = message?.Trim();
        if (string.IsNullOrEmpty(trimmedCode) && string.IsNullOrEmpty(trimmedMessage)) return null;

        var combined = $"{trimmedCode} {trimmedMessage}".ToLowerInvariant();

        if (combined.Contains("lease expired", StringComparison.Ordinal)) return StoredErrorCodes.LeaseExpired;
        if (combined.Contains("after send started", StringComparison.Ordinal)
            || combined.Contains("unknown_delivery", StringComparison.Ordinal)
            || combined.Contains("delivery unknown", StringComparison.Ordinal)
            || combined.Contains("delivery outcome unknown", StringComparison.Ordinal))
            return StoredErrorCodes.TelegramUnknownDelivery;

        if (!string.IsNullOrEmpty(trimmedCode))
        {
            if (trimmedCode.StartsWith("telegram_", StringComparison.OrdinalIgnoreCase) && TelegramCodeSet.Contains(trimmedCode))
                return trimmedCode.ToLowerInvariant();
            if (CodeAliases.TryGetValue(trimmedCode, out var mapped)) return mapped;
            if (KnownCodeSet.Contains(trimmedCode)) return trimmedCode.ToLowerInvariant();
        }

        if (combined.Contains("no suitable posts", StringComparison.Ordinal)) return StoredErrorCodes.NoResults;
        if (combined.Contains("not registered in the provider catalog", StringComparison.Ordinal)
            || combined.Contains("provider key is not registered", StringComparison.Ordinal))
            return StoredErrorCodes.ProviderNotRegistered;
        if (combined.Contains("matoi unauthorized", StringComparison.Ordinal)) return StoredErrorCodes.Unauthorized;

        if (ContainsAny(combined,
                "no file url", "invalid file url", "failed to download media", "no media url",
                "wrong file", "wrong type", "photo_invalid", "too big", "too large", "too_large",
                "image_process_failed", "no_media", "no_url", "bad_url"))
            return StoredErrorCodes.TelegramBadMedia;

        if (ContainsAny(combined,
                "not enough rights", "have no rights", "no rights", "need administrator",
                "chat_write_forbidden", "chat_admin_required"))
            return StoredErrorCodes.TelegramNoRights;

        if (ContainsAny(combined,
                "chat not found", "chat_id is empty", "peer_id_invalid", "chat_invalid",
                "username_invalid", "bot was blocked", "channel_private", "not a member of the channel"))
            return StoredErrorCodes.TelegramInvalidChat;

        if (combined.Contains("rate limited", StringComparison.Ordinal)) return StoredErrorCodes.RateLimited;
        if (ContainsAny(combined, "too many requests", "retry after", "flood", "429"))
            return StoredErrorCodes.TelegramRateLimit;

        if (ContainsAny(combined, "request timed out", "timed out", "timeout"))
            return StoredErrorCodes.Timeout;

        if (combined.Contains("invalid json", StringComparison.Ordinal)) return StoredErrorCodes.InvalidResponse;
        if (combined.Contains("gateway unavailable", StringComparison.Ordinal)) return StoredErrorCodes.Unavailable;

        if (combined.Contains("unauthorized", StringComparison.Ordinal)) return StoredErrorCodes.TelegramInvalidToken;

        if (ContainsAny(combined,
                "internal server error", "bad gateway", "service unavailable", "gateway timeout",
                "temporarily unavailable", "exception"))
            return StoredErrorCodes.TelegramTemporary;

        if (ContainsAny(combined,
                "network", "connection refused", "connection reset", "no such host", "name or service not known"))
            return StoredErrorCodes.TelegramNetworkBeforeSend;

        if (combined.Trim().Equals("failed", StringComparison.Ordinal)
            || combined.Contains("publishing failed", StringComparison.Ordinal))
            return StoredErrorCodes.PublishingFailed;

        if (ContainsAny(combined, "bad request:", "forbidden:")) return StoredErrorCodes.TelegramPermanent;

        if (!string.IsNullOrEmpty(trimmedCode) && int.TryParse(trimmedCode, out var status))
        {
            if (status == 401) return StoredErrorCodes.TelegramInvalidToken;
            if (status == 429) return StoredErrorCodes.TelegramRateLimit;
            if (status >= 500) return StoredErrorCodes.TelegramTemporary;
            if (status >= 400) return StoredErrorCodes.TelegramPermanent;
        }

        return null;
    }

    public static bool IsInternalCode(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return false;
        if (int.TryParse(trimmed, out _)) return true;
        return KnownCodeSet.Contains(trimmed) || CodeAliases.ContainsKey(trimmed);
    }

    public static bool IsKnownFixedMessage(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return true;
        var trimmed = message.Trim();
        if (KnownFixedMessages.Contains(trimmed) || Regex.IsMatch(trimmed, @"^HTTP \d{3}$", RegexOptions.IgnoreCase))
            return true;
        foreach (var prefix in new[] { "Bad Request: ", "Forbidden: " })
        {
            if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && KnownFixedMessages.Contains(trimmed[prefix.Length..]))
                return true;
        }
        return false;
    }

    private static bool ContainsAny(string haystack, params string[] needles)
    {
        foreach (var needle in needles)
        {
            if (haystack.Contains(needle, StringComparison.Ordinal)) return true;
        }
        return false;
    }
}

public static class StoredErrorFormatter
{
    public static StoredErrorDisplay Format(IStringLocalizer<Messages> localizer, string? code, string? message)
    {
        if (string.IsNullOrWhiteSpace(code) && string.IsNullOrWhiteSpace(message))
            return new StoredErrorDisplay(null, null);

        var normalized = StoredErrorClassifier.Classify(code, message);
        if (normalized is null)
        {
            var trimmedCode = code?.Trim();
            var raw = !string.IsNullOrWhiteSpace(message) ? message.Trim() : trimmedCode;
            var summary = localizer["stored_error.unknown"].Value;
            return new StoredErrorDisplay(trimmedCode, $"{summary}: {raw}");
        }

        var localized = localizer[$"stored_error.{normalized}"].Value;
        var detail = message?.Trim();
        if (!string.IsNullOrEmpty(detail)
            && !StoredErrorClassifier.IsKnownFixedMessage(detail)
            && !StoredErrorClassifier.IsInternalCode(detail)
            && !string.Equals(detail, code?.Trim(), StringComparison.OrdinalIgnoreCase)
            && !string.Equals(detail, normalized, StringComparison.OrdinalIgnoreCase))
        {
            return new StoredErrorDisplay(normalized, $"{localized}: {detail}");
        }

        return new StoredErrorDisplay(normalized, localized);
    }
}
