using NodaTime;

namespace Venera.Domain.Entities;

public class SendWindow
{
    public string Key { get; set; } = string.Empty; // chat:{id} | bot:{token_id}
    public Instant NextAllowedAt { get; set; }
}
