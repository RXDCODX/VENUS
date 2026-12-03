namespace Venera.Infrastructure.Telegram;

public sealed class TelegramOptions
{
    public string BotToken { get; set; } = string.Empty;
    public int MinSendIntervalSeconds { get; set; } = 3;
}
