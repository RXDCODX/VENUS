using Venera.Domain.Enums;
using NodaTime;

namespace Venera.Domain.Entities;

public class PublicationAttempt
{
    public Guid Id { get; set; }
    public Guid PublicationId { get; set; }
    public int AttemptNumber { get; set; }

    public Instant StartedAt { get; set; }
    public Instant? FinishedAt { get; set; }
    public AttemptStatus Status { get; set; } = AttemptStatus.Sending;

    public string? TelegramErrorCode { get; set; }
    public int? HttpStatus { get; set; }
    public int? RetryAfterSeconds { get; set; }
    public string? ErrorMessage { get; set; }
    public string? TelegramMessageId { get; set; }
    public string? RequestId { get; set; }

    public Publication? Publication { get; set; }
}
