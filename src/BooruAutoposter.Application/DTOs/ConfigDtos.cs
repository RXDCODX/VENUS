using Venera.Domain.Enums;

namespace Venera.Application.DTOs;

public sealed record ProviderConfigDto(string ProviderKey, int Priority, bool Enabled);

public sealed record CreateAutoPostConfigRequest(
    string Name,
    string TelegramChatId,
    List<ProviderConfigDto> Providers,
    string TagsQuery,
    List<string> AllowedRatings,
    string UnknownRatingPolicy,
    string CronExpression,
    string TimeZoneId,
    string ProviderStrategy,
    int MaxQueueSize);

public sealed record UpdateAutoPostConfigRequest(
    string Name,
    string TelegramChatId,
    List<ProviderConfigDto> Providers,
    string TagsQuery,
    List<string> AllowedRatings,
    string UnknownRatingPolicy,
    string CronExpression,
    string TimeZoneId,
    string ProviderStrategy,
    int MaxQueueSize,
    bool Enabled);

public sealed record AutoPostConfigResponse(
    Guid Id,
    string Name,
    bool Enabled,
    string? ArchivedAt,
    string TelegramChatId,
    string? TelegramChatTitle,
    string? TelegramChatUsername,
    string CronExpression,
    string TimeZoneId,
    string TagsQuery,
    List<string> AllowedRatings,
    string UnknownRatingPolicy,
    string ProviderStrategy,
    int PostsPerTick,
    int MaxQueueSize,
    int SearchPageCursor,
    string? LastSearchAt,
    string? LastPublishAt,
    string? LastErrorCode,
    string? LastErrorMessage,
    string CreatedAt,
    string UpdatedAt,
    List<ProviderConfigDto> Providers,
    int QueueCount);

public sealed record TelegramChannelCheckResponse(bool Ok, string? ChatId, string? Title, string? Username, string? Type, bool CanPost, string? Error);

public sealed record SearchTestRequest(
    List<ProviderConfigDto> Providers,
    string TagsQuery,
    List<string> AllowedRatings,
    string UnknownRatingPolicy,
    string ProviderStrategy);

public sealed record SearchTestResultDto(string ProviderKey, string ExternalPostId, string? PreviewUrl, string? FileUrl, string? Rating, List<string> Tags);
public sealed record SearchTestResponse(bool Ok, List<SearchTestResultDto> Results, string? Error, string? UsedProvider);

public sealed record PublicationResponse(
    Guid Id,
    Guid ConfigId,
    Guid CandidateId,
    string Status,
    string? ScheduledAt,
    string? PublishedAt,
    string? TelegramMessageId,
    int AttemptCount,
    string? NextAttemptAt,
    string? LastErrorCode,
    string? LastErrorMessage,
    string ProviderKey,
    string ExternalPostId,
    string? PreviewUrl,
    string? FileUrl,
    string? Rating,
    string? SourceUrl,
    string CreatedAt);

public sealed record DashboardStatsResponse(
    int ActiveConfigs,
    int QueuedPublications,
    int PublishedLast24h,
    int FailedLast24h,
    int DeliveryUnknown,
    string? LastPublishAt,
    Dictionary<string, string> ComponentHealth);
