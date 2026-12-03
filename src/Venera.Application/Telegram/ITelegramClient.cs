namespace Venera.Application.Telegram;

public interface ITelegramClient
{
    Task<TelegramChatInfo?> GetChatAsync(string chatId, CancellationToken ct = default);
    Task<TelegramMemberInfo?> GetMyChatMemberAsync(string chatId, CancellationToken ct = default);
    Task<TelegramSendResult> SendPhotoAsync(string chatId, Stream photo, string fileName, string? caption, CancellationToken ct = default);
}
