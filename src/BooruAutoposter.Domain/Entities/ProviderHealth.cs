using NodaTime;

namespace Venera.Domain.Entities;

public class ProviderHealth
{
    public string ProviderKey { get; set; } = string.Empty;
    public Instant? LastSuccessAt { get; set; }
    public Instant? LastFailureAt { get; set; }
    public int ConsecutiveFailures { get; set; }
    public Instant? CooldownUntil { get; set; }
    public string? LastErrorCode { get; set; }
    public string? LastErrorMessage { get; set; }
}
