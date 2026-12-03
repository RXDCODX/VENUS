using Venera.Domain.Enums;
using NodaTime;

namespace Venera.Domain.Entities;

public class AutopostConfig
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool Enabled { get; set; }
    public Instant? ArchivedAt { get; set; }

    public string TelegramChatId { get; set; } = string.Empty;
    public string? TelegramChatTitle { get; set; }
    public string? TelegramChatUsername { get; set; }

    public string CronExpression { get; set; } = "0 0 * ? * *";
    public string TimeZoneId { get; set; } = "UTC";
    public string TagsQuery { get; set; } = string.Empty;
    public List<ImageRating> AllowedRatings { get; set; } = [ImageRating.General];
    public UnknownRatingPolicy UnknownRatingPolicy { get; set; } = UnknownRatingPolicy.Reject;
    public ProviderStrategy ProviderStrategy { get; set; } = ProviderStrategy.Single;
    public int PostsPerTick { get; set; } = 1;
    public int MaxQueueSize { get; set; } = 50;
    public int SearchPageCursor { get; set; }

    public Instant? LastSearchAt { get; set; }
    public Instant? LastPublishAt { get; set; }
    public string? LastErrorCode { get; set; }
    public string? LastErrorMessage { get; set; }

    public Instant CreatedAt { get; set; }
    public Instant UpdatedAt { get; set; }

    public List<AutopostConfigProvider> Providers { get; set; } = [];
    public List<Publication> Publications { get; set; } = [];
}
