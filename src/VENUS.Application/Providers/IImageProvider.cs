using VENUS.Application.Matoi;

namespace VENUS.Application.Providers;

/// <summary>A single image source: search, tag completion and media retrieval behind one shape.</summary>
public interface IImageProvider
{
    ProviderDescriptor Descriptor { get; }

    Task<ProviderSearchResult> SearchAsync(ProviderQuery query, CancellationToken ct = default);

    /// <summary>Returns an empty list when the provider has no <see cref="ProviderCapabilities.TagCompletion"/>.</summary>
    Task<IReadOnlyList<string>> CompleteTagsAsync(string partialTag, CancellationToken ct = default);

    Task<MediaStreamResult> OpenMediaAsync(ProviderMediaRef media, MediaLimits limits, CancellationToken ct = default);
}
