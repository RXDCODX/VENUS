namespace VENUS.Application.Providers;

/// <summary>Lookup of configured adapters by their <see cref="ProviderKeys"/> key.</summary>
public interface IProviderRegistry
{
    bool TryGet(string key, out IImageProvider provider);

    /// <exception cref="KeyNotFoundException">No adapter is registered under <paramref name="key"/>.</exception>
    IImageProvider Get(string key);

    IReadOnlyCollection<IImageProvider> All { get; }

    IReadOnlyList<ProviderDescriptor> Descriptors { get; }

    bool Contains(string key);
}
