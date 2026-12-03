namespace Venera.Application.Telegram;

public sealed record TelegramChatInfo(string Id, string? Title, string? Username, string? Type);
public sealed record TelegramMemberInfo(string Status, bool CanPostMessages);
public sealed record TelegramSendResult(bool Success, string? MessageId, TelegramErrorInfo? Error = null);

public sealed record TelegramErrorInfo(string Category, int? HttpStatus, string? Code, string? Description, int? RetryAfterSeconds, bool Retryable);

public static class TelegramErrorCategory
{
    public const string RateLimit = "rate_limit";
    public const string Temporary = "temporary";
    public const string NetworkBeforeSend = "network_before_send";
    public const string UnknownDelivery = "unknown_delivery";
    public const string InvalidToken = "invalid_token";
    public const string NoRights = "no_rights";
    public const string InvalidChat = "invalid_chat";
    public const string BadMedia = "bad_media";
    public const string Permanent = "permanent";
}
