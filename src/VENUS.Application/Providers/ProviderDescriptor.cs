namespace VENUS.Application.Providers;

/// <summary>Identity and capabilities advertised by a provider adapter.</summary>
public sealed record ProviderDescriptor(
    string Key,
    string DisplayName,
    ProviderFamily Family,
    ProviderCapabilities Capabilities,
    ProviderPolicy Policy)
{
    public bool Has(ProviderCapabilities flag) => (Capabilities & flag) == flag;
}
