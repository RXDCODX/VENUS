namespace VENUS.Application.Providers;

/// <summary>Minimal reference needed to fetch media for an already discovered post.</summary>
public sealed record ProviderMediaRef(
    string ProviderKey,
    Uri FileUri,
    Uri? PreviewUri = null,
    Uri? SampleUri = null);
