using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using VENUS.Application.Localization;
using VENUS.Common.Localization;

namespace VENUS.UnitTests.Localization;

public sealed class StoredErrorFormatterTests
{
    [Theory]
    [InlineData("ru", "telegram_no_rights", "У бота нет прав на публикацию в этом чате")]
    [InlineData("en", "telegram_no_rights", "Bot has no rights to post in this chat")]
    public void New_telegram_code_is_localized_and_known_description_not_duplicated(
        string culture,
        string code,
        string expected)
    {
        var display = Format(culture, code, "Bad Request: not enough rights to send photos to the chat");

        Assert.Equal("telegram_no_rights", display.Code);
        Assert.Equal(expected, display.Message);
    }

    [Theory]
    [InlineData("ru", "400", "Bad Request: chat not found", "telegram_invalid_chat", "Чат Telegram не найден или недоступен")]
    [InlineData("en", "400", "Bad Request: chat not found", "telegram_invalid_chat", "Telegram chat not found or inaccessible")]
    [InlineData("ru", "no_url", "No file URL", "telegram_bad_media", "Некорректное медиа для Telegram")]
    [InlineData("en", "no_url", "No file URL", "telegram_bad_media", "Invalid media for Telegram")]
    public void Legacy_codes_and_telegram_messages_are_mapped_and_fixed_text_is_not_duplicated(
        string culture,
        string code,
        string message,
        string expectedCode,
        string expectedMessage)
    {
        var display = Format(culture, code, message);

        Assert.Equal(expectedCode, display.Code);
        Assert.Equal(expectedMessage, display.Message);
    }

    [Theory]
    [InlineData("ru", "no_results", "No suitable posts found in this cycle", "Подходящих постов в этом цикле не найдено")]
    [InlineData("en", "no_results", "No suitable posts found in this cycle", "No suitable posts found in this cycle")]
    [InlineData("ru", "lease_expired", "Lease expired while sending; delivery outcome unknown", "Срок аренды публикации истёк; результат доставки неизвестен")]
    [InlineData("en", "lease_expired", "Lease expired while sending; delivery outcome unknown", "Lease expired while sending; delivery outcome unknown")]
    public void Known_fixed_legacy_messages_are_localized_once(
        string culture,
        string code,
        string message,
        string expectedMessage)
    {
        var display = Format(culture, code, message);

        Assert.Equal(code, display.Code);
        Assert.Equal(expectedMessage, display.Message);
    }

    [Fact]
    public void Legacy_message_without_code_is_classified()
    {
        var display = Format("ru", null, "No suitable posts found in this cycle");

        Assert.Equal("no_results", display.Code);
        Assert.Equal("Подходящих постов в этом цикле не найдено", display.Message);
        Assert.DoesNotContain("No suitable", display.Message);
    }

    [Theory]
    [InlineData("ru", "Telegram ограничил частоту отправки")]
    [InlineData("en", "Telegram rate limit exceeded")]
    public void Known_category_keeps_extra_upstream_detail(string culture, string expectedSummary)
    {
        var display = Format(culture, "429", "Too Many Requests: retry after 30");

        Assert.Equal("telegram_rate_limit", display.Code);
        Assert.Equal($"{expectedSummary}: Too Many Requests: retry after 30", display.Message);
    }

    [Theory]
    [InlineData("ru", "Неизвестная ошибка")]
    [InlineData("en", "Unknown error")]
    public void Unknown_error_includes_localized_category_and_raw_detail(string culture, string expectedCategory)
    {
        var display = Format(culture, "brand_new_code", "upstream exploded");

        Assert.Equal("brand_new_code", display.Code);
        Assert.Equal($"{expectedCategory}: upstream exploded", display.Message);
    }

    [Fact]
    public void Unknown_error_without_message_keeps_code_as_detail()
    {
        var display = Format("en", "brand_new_code", null);

        Assert.Equal("brand_new_code", display.Code);
        Assert.Equal("Unknown error: brand_new_code", display.Message);
    }

    [Fact]
    public void No_error_returns_empty_display()
    {
        var display = Format("ru", null, null);

        Assert.Null(display.Code);
        Assert.Null(display.Message);
    }

    private static StoredErrorDisplay Format(string culture, string? code, string? message)
    {
        var previousCulture = CultureInfo.CurrentCulture;
        var previousUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            var cultureInfo = CultureInfo.GetCultureInfo(culture);
            CultureInfo.CurrentCulture = cultureInfo;
            CultureInfo.CurrentUICulture = cultureInfo;

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddLocalization();
            using var provider = services.BuildServiceProvider();
            var localizer = provider.GetRequiredService<IStringLocalizer<Messages>>();
            return StoredErrorFormatter.Format(localizer, code, message);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUiCulture;
        }
    }
}
