using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using VENUS.Common.Localization;

namespace VENUS.UnitTests.Localization;

public sealed class RequestLocalizationTests
{
    [Theory]
    [InlineData(null, "ru")]
    [InlineData("", "ru")]
    [InlineData("ru-RU,ru;q=0.9,en;q=0.8", "ru")]
    [InlineData("en-US,en;q=0.9", "en")]
    [InlineData("en;q=0.9,ru;q=0.8", "en")]
    [InlineData("fr-FR,fr;q=0.9", "ru")]
    [InlineData("de-DE,en;q=0.9", "en")]
    [InlineData("en-GB;q=0.7,ru;q=0.9", "ru")]
    public async Task Selects_culture_from_accept_language_with_russian_default(string? header, string expected)
    {
        var culture = await ResolveCultureAsync(header);

        Assert.Equal(expected, culture);
    }

    private static async Task<string> ResolveCultureAsync(string? acceptLanguage)
    {
        var options = new RequestLocalizationOptions();
        LocalizationDefaults.ConfigureRequestLocalization(options);

        var context = new DefaultHttpContext();
        if (acceptLanguage is not null)
            context.Request.Headers.AcceptLanguage = acceptLanguage;

        string? observed = null;
        var middleware = new RequestLocalizationMiddleware(
            _ =>
            {
                observed = CultureInfo.CurrentUICulture.Name;
                return Task.CompletedTask;
            },
            Options.Create(options),
            NullLoggerFactory.Instance);

        await middleware.Invoke(context);
        return observed ?? "";
    }
}
