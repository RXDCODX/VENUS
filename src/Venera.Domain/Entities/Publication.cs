using Venera.Domain.Enums;
using NodaTime;

namespace Venera.Domain.Entities;

public class Publication
{
    public Guid Id { get; set; }
    public Guid ConfigId { get; set; }
    public Guid CandidateId { get; set; }

    public PublicationStatus Status { get; set; } = PublicationStatus.Queued;
    public Instant? ScheduledAt { get; set; }

    public Instant? ClaimedAt { get; set; }
    public string? ClaimedBy { get; set; }
    public Instant? LeaseUntil { get; set; }

    public Instant? PublishedAt { get; set; }
    public string? TelegramChatId { get; set; }
    public string? TelegramMessageId { get; set; }

    public int AttemptCount { get; set; }
    public Instant? NextAttemptAt { get; set; }
    public string? LastErrorCode { get; set; }
    public string? LastErrorMessage { get; set; }

    public Instant CreatedAt { get; set; }
    public Instant UpdatedAt { get; set; }

    public AutopostConfig? Config { get; set; }
    public PostCandidate? Candidate { get; set; }
    public List<PublicationAttempt> Attempts { get; set; } = [];
}
