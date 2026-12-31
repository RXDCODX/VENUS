using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Localization;

namespace VENUS.Common.Localization;

public static class LocalizationDefaults
{
    public const string DefaultCulture = "ru";
    public const string EnglishCulture = "en";

    public static CultureInfo[] SupportedCultures { get; } =
    [
        new CultureInfo(DefaultCulture),
        new CultureInfo(EnglishCulture)
    ];

    public static void ConfigureRequestLocalization(RequestLocalizationOptions options)
    {
        options.DefaultRequestCulture = new RequestCulture(DefaultCulture);
        options.SupportedCultures = SupportedCultures;
        options.SupportedUICultures = SupportedCultures;
        options.FallBackToParentCultures = true;
        options.FallBackToParentUICultures = true;
        options.RequestCultureProviders = [new AcceptLanguageHeaderRequestCultureProvider()];
    }
}
