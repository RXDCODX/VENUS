using NodaTime;

namespace Venera.Domain.Entities;

public class AuditEvent
{
    public Guid Id { get; set; }
    public string? UserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string? EntityId { get; set; }
    public string? DetailsJson { get; set; }
    public Instant CreatedAt { get; set; }
}
