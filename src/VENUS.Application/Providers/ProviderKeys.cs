namespace VENUS.Application.Providers;

/// <summary>Stable configuration keys for known providers. Not every key has an adapter yet.</summary>
public static class ProviderKeys
{
    public const string Danbooru = "danbooru";
    public const string Gelbooru = "gelbooru";
    public const string Safebooru = "safebooru";
    public const string Yandere = "yandere";
    public const string Konachan = "konachan";
    public const string AnimePictures = "animepictures";
    public const string Wallhaven = "wallhaven";
    public const string Aibooru = "aibooru";
    public const string Rule34 = "rule34";
    public const string Realbooru = "realbooru";
    public const string E621 = "e621";

    public static readonly IReadOnlyList<string> All =
    [
        Danbooru,
        Gelbooru,
        Safebooru,
        Yandere,
        Konachan,
        AnimePictures,
        Wallhaven,
        Aibooru,
        Rule34,
        Realbooru,
        E621
    ];
}
