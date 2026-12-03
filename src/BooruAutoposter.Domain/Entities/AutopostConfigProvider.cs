using NodaTime;

namespace Venera.Domain.Entities;

public class AutopostConfigProvider
{
    public Guid Id { get; set; }
    public Guid ConfigId { get; set; }
    public string ProviderKey { get; set; } = string.Empty;
    public int Priority { get; set; }
    public bool Enabled { get; set; } = true;
    public Instant CreatedAt { get; set; }

    public AutopostConfig? Config { get; set; }
}
