using VENUS.Application.Matoi;
using VENUS.Application.Providers;
using VENUS.Infrastructure.Providers.Rating;

namespace VENUS.Infrastructure.Providers;

/// <summary>Builds one adapter per catalog entry and exposes them by provider key.</summary>
public sealed class ProviderRegistry : IProviderRegistry
{
    private readonly Dictionary<string, IImageProvider> _providers;
    private readonly IReadOnlyCollection<IImageProvider> _all;

    public ProviderRegistry(IMatoiClient matoi, IMediaFetcher media)
    {
        _providers = new Dictionary<string, IImageProvider>(StringComparer.OrdinalIgnoreCase);

        foreach (var descriptor in ProviderCatalog.All)
        {
            var provider = new MatoiGatewayProvider(
                descriptor,
                matoi,
                media,
                RatingVocabularyFactory.Create(descriptor));

            _providers[descriptor.Key] = provider;
        }

        _all = _providers.Values.ToArray();
    }

    public bool TryGet(string key, out IImageProvider provider)
    {
        if (_providers.TryGetValue(key, out var found))
        {
            provider = found;
            return true;
        }

        provider = null!;
        return false;
    }

    /// <exception cref="KeyNotFoundException">No adapter is registered under <paramref name="key"/>.</exception>
    public IImageProvider Get(string key)
        => _providers.TryGetValue(key, out var provider)
            ? provider
            : throw new KeyNotFoundException($"No provider adapter is registered for key '{key}'.");

    public IReadOnlyCollection<IImageProvider> All => _all;

    public IReadOnlyList<ProviderDescriptor> Descriptors => ProviderCatalog.All;

    public bool Contains(string key) => _providers.ContainsKey(key);
}
