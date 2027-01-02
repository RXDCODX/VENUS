using System.Text.Json;
using VENUS.Application.DTOs;
using VENUS.Application.Localization;
using VENUS.Application.Providers;
using VENUS.Application.Services;
using VENUS.Application.Telegram;
using VENUS.Common;
using VENUS.Common.Localization;
using VENUS.Domain.Entities;
using VENUS.Domain.Enums;
using VENUS.Infrastructure.Data;
using VENUS.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using NodaTime;
using Quartz;
using AppClock = VENUS.Common.IClock;

namespace VENUS.Infrastructure.Services;

public sealed class ConfigService : IConfigService
{
    private readonly AppDbContext _db;
    private readonly AppClock _clock;
    private readonly ITelegramClient _telegram;
    private readonly IProviderRegistry _registry;
    private readonly ISchedulerFactory _schedulerFactory;
    private readonly ILogger<ConfigService> _logger;
    private readonly IStringLocalizer<Messages> _localizer;

    public ConfigService(AppDbContext db, AppClock clock, ITelegramClient telegram, IProviderRegistry registry, ISchedulerFactory schedulerFactory, ILogger<ConfigService> logger, IStringLocalizer<Messages> localizer)
    {
        _db = db; _clock = clock; _telegram = telegram; _registry = registry; _schedulerFactory = schedulerFactory; _logger = logger; _localizer = localizer;
    }

    public async Task<List<AutoPostConfigResponse>> GetAllAsync(CancellationToken ct = default)
    {
        var configs = await _db.AutopostConfigs
            .Include(c => c.Providers)
            .Include(c => c.Publications)
            .Where(c => c.ArchivedAt == null)
            .OrderByDescending(c => c.UpdatedAt)
            .AsNoTracking()
            .ToListAsync(ct);
        return configs.Select(ToResponse).ToList();
    }

    public async Task<AutoPostConfigResponse?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var c = await _db.AutopostConfigs.Include(x => x.Providers).Include(x => x.Publications)
            .AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return c == null ? null : ToResponse(c);
    }

    public async Task<Result<AutoPostConfigResponse>> CreateAsync(CreateAutoPostConfigRequest request, string? userId, CancellationToken ct = default)
    {
        var validation = ValidateRequest(request.Name, request.TelegramChatId, request.TagsQuery, request.CronExpression, request.TimeZoneId, request.Providers, request.AllowedRatings, request.MaxQueueSize);
        if (validation != null) return Result.Fail<AutoPostConfigResponse>("validation_error", validation);

        var normalizedChatId = request.TelegramChatId.Trim();
        // normalize via telegram if possible
        var chatCheck = await CheckChannelInternal(normalizedChatId, ct);
        if (chatCheck.Ok && !string.IsNullOrWhiteSpace(chatCheck.ChatId)) normalizedChatId = chatCheck.ChatId!;

        var now = _clock.Now;
        var entity = new AutopostConfig
        {
            Id = Guid.NewGuid(),
            Name = request.Name.Trim(),
            Enabled = false,
            TelegramChatId = normalizedChatId,
            TelegramChatTitle = chatCheck.Title,
            TelegramChatUsername = chatCheck.Username,
            CronExpression = request.CronExpression.Trim(),
            TimeZoneId = request.TimeZoneId.Trim(),
            TagsQuery = request.TagsQuery.Trim(),
            AllowedRatings = ParseRatings(request.AllowedRatings),
            UnknownRatingPolicy = ParseUnknownPolicy(request.UnknownRatingPolicy),
            ProviderStrategy = ParseStrategy(request.ProviderStrategy),
            PostsPerTick = 1,
            MaxQueueSize = Math.Clamp(request.MaxQueueSize, 1, 500),
            SearchPageCursor = 0,
            CreatedAt = now,
            UpdatedAt = now
        };
        entity.Providers = request.Providers.Select(p => new AutopostConfigProvider
        {
            Id = Guid.NewGuid(),
            ConfigId = entity.Id,
            ProviderKey = p.ProviderKey.Trim().ToLowerInvariant(),
            Priority = p.Priority,
            Enabled = p.Enabled,
            CreatedAt = now
        }).ToList();

        _db.AutopostConfigs.Add(entity);
        _db.AuditEvents.Add(Audit(userId, "config.create", "autopost_config", entity.Id.ToString(), new { entity.Name }));
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            return Result.Fail<AutoPostConfigResponse>("conflict", _localizer["config.conflict_active_channel"].Value);
        }
        return Result.Ok(ToResponse(await LoadFull(entity.Id, ct)));
    }

    public async Task<Result<AutoPostConfigResponse>> UpdateAsync(Guid id, UpdateAutoPostConfigRequest request, string? userId, CancellationToken ct = default)
    {
        var entity = await _db.AutopostConfigs.Include(x => x.Providers).Include(x => x.Publications).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entity == null) return Result.Fail<AutoPostConfigResponse>("not_found", _localizer["config.not_found"].Value);
        var validation = ValidateRequest(request.Name, request.TelegramChatId, request.TagsQuery, request.CronExpression, request.TimeZoneId, request.Providers, request.AllowedRatings, request.MaxQueueSize);
        if (validation != null) return Result.Fail<AutoPostConfigResponse>("validation_error", validation);

        var normalizedChatId = request.TelegramChatId.Trim();
        var chatCheck = await CheckChannelInternal(normalizedChatId, ct);
        if (chatCheck.Ok && !string.IsNullOrWhiteSpace(chatCheck.ChatId)) normalizedChatId = chatCheck.ChatId!;

        var cronChanged = !string.Equals(entity.CronExpression, request.CronExpression.Trim(), StringComparison.Ordinal) || !string.Equals(entity.TimeZoneId, request.TimeZoneId.Trim(), StringComparison.OrdinalIgnoreCase);

        entity.Name = request.Name.Trim();
        entity.TelegramChatId = normalizedChatId;
        entity.TelegramChatTitle = chatCheck.Title ?? entity.TelegramChatTitle;
        entity.TelegramChatUsername = chatCheck.Username ?? entity.TelegramChatUsername;
        entity.CronExpression = request.CronExpression.Trim();
        entity.TimeZoneId = request.TimeZoneId.Trim();
        entity.TagsQuery = request.TagsQuery.Trim();
        entity.AllowedRatings = ParseRatings(request.AllowedRatings);
        entity.UnknownRatingPolicy = ParseUnknownPolicy(request.UnknownRatingPolicy);
        entity.ProviderStrategy = ParseStrategy(request.ProviderStrategy);
        entity.MaxQueueSize = Math.Clamp(request.MaxQueueSize, 1, 500);
        entity.Enabled = request.Enabled && entity.ArchivedAt == null;
        entity.UpdatedAt = _clock.Now;

        _db.AutopostConfigProviders.RemoveRange(entity.Providers);
        entity.Providers = request.Providers.Select(p => new AutopostConfigProvider
        {
            Id = Guid.NewGuid(), ConfigId = entity.Id, ProviderKey = p.ProviderKey.Trim().ToLowerInvariant(), Priority = p.Priority, Enabled = p.Enabled, CreatedAt = _clock.Now
        }).ToList();
        _db.AutopostConfigProviders.AddRange(entity.Providers);

        if (cronChanged)
        {
            await RescheduleQueuedAsync(entity, ct);
        }

        _db.AuditEvents.Add(Audit(userId, "config.update", "autopost_config", entity.Id.ToString(), new { entity.Name }));
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            return Result.Fail<AutoPostConfigResponse>("conflict", _localizer["config.conflict_active_channel"].Value);
        }
        await SyncSchedulerForConfig(entity, ct);
        return Result.Ok(ToResponse(await LoadFull(entity.Id, ct)));
    }

    public async Task<Result> ArchiveAsync(Guid id, string? userId, CancellationToken ct = default)
    {
        var entity = await _db.AutopostConfigs.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entity == null) return Result.Fail("not_found", _localizer["config.not_found"].Value);
        entity.Enabled = false;
        entity.ArchivedAt = _clock.Now;
        entity.UpdatedAt = _clock.Now;
        _db.AuditEvents.Add(Audit(userId, "config.archive", "autopost_config", entity.Id.ToString(), null));
        await _db.SaveChangesAsync(ct);
        await DeleteSchedulerForConfig(entity.Id, ct);
        return Result.Ok();
    }

    public async Task<Result<AutoPostConfigResponse>> EnableAsync(Guid id, string? userId, CancellationToken ct = default)
    {
        var entity = await _db.AutopostConfigs.Include(x => x.Providers).Include(x => x.Publications).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entity == null) return Result.Fail<AutoPostConfigResponse>("not_found", _localizer["config.not_found"].Value);
        if (entity.ArchivedAt != null) return Result.Fail<AutoPostConfigResponse>("invalid_state", _localizer["config.archived_cannot_enable"].Value);
        entity.Enabled = true;
        entity.UpdatedAt = _clock.Now;
        _db.AuditEvents.Add(Audit(userId, "config.enable", "autopost_config", entity.Id.ToString(), null));
        try { await _db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex)) { return Result.Fail<AutoPostConfigResponse>("conflict", _localizer["config.conflict_active_channel"].Value); }
        await SyncSchedulerForConfig(entity, ct);
        return Result.Ok(ToResponse(await LoadFull(id, ct)));
    }

    public async Task<Result<AutoPostConfigResponse>> DisableAsync(Guid id, string? userId, CancellationToken ct = default)
    {
        var entity = await _db.AutopostConfigs.Include(x => x.Providers).Include(x => x.Publications).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entity == null) return Result.Fail<AutoPostConfigResponse>("not_found", _localizer["config.not_found"].Value);
        entity.Enabled = false;
        entity.UpdatedAt = _clock.Now;
        _db.AuditEvents.Add(Audit(userId, "config.disable", "autopost_config", entity.Id.ToString(), null));
        await _db.SaveChangesAsync(ct);
        await PauseSchedulerForConfig(id, ct);
        return Result.Ok(ToResponse(await LoadFull(id, ct)));
    }

    public async Task<Result<TelegramChannelCheckResponse>> ValidateChannelAsync(string chatId, CancellationToken ct = default)
    {
        var r = await CheckChannelInternal(chatId, ct);
        return Result.Ok(r);
    }

    public async Task<Result<SearchTestResponse>> SearchTestAsync(SearchTestRequest request, CancellationToken ct = default)
    {
        var providers = request.Providers.Where(p => p.Enabled).OrderBy(p => p.Priority).Select(p => p.ProviderKey).ToList();
        if (providers.Count == 0) return Result.Ok(new SearchTestResponse(false, [], _localizer["config.search.no_providers"].Value, null));
        var allowed = ParseRatings(request.AllowedRatings);
        var unknownPolicy = ParseUnknownPolicy(request.UnknownRatingPolicy);
        var tags = SplitTags(request.TagsQuery);
        foreach (var key in providers)
        {
            // A key with no registered adapter is surfaced to the caller instead of being skipped silently.
            if (!_registry.Contains(key))
                return Result.Ok(new SearchTestResponse(false, [], _localizer["config.search.provider_not_registered", key].Value, key));

            var query = new ProviderQuery(tags, 10, "page:1", true, allowed.ToHashSet(), unknownPolicy);
            var res = await _registry.Get(key).SearchAsync(query, ct);
            if (res.State == ProviderSearchState.Success)
            {
                var filtered = res.Posts
                    .Where(post => IsRatingAllowed(post.Rating, allowed, unknownPolicy))
                    .Take(12)
                    .Select(post => new SearchTestResultDto(
                        key,
                        post.ExternalId,
                        (post.PreviewUri ?? post.SampleUri)?.ToString(),
                        post.FileUri?.ToString(),
                        post.Rating.ToString(),
                        post.Tags.Take(20).ToList()))
                    .ToList();
                return Result.Ok(new SearchTestResponse(true, filtered, null, key));
            }
            if (res.State is ProviderSearchState.Unauthorized)
            {
                var summary = _localizer["config.search.unauthorized"].Value;
                var raw = res.ErrorMessage?.Trim();
                var message = StoredErrorClassifier.IsKnownFixedMessage(raw) ? summary : $"{summary}: {raw}";
                return Result.Ok(new SearchTestResponse(false, [], message, key));
            }
            // else try next
        }
        return Result.Ok(new SearchTestResponse(false, [], _localizer["config.search.no_results_or_unavailable"].Value, null));
    }

    public async Task SyncSchedulersAsync(CancellationToken ct = default)
    {
        var configs = await _db.AutopostConfigs.Where(c => c.ArchivedAt == null).Include(c => c.Providers).ToListAsync(ct);
        var scheduler = await _schedulerFactory.GetScheduler(ct);
        foreach (var c in configs)
        {
            await SyncSchedulerForConfig(c, scheduler, ct);
        }
    }

    private async Task<TelegramChannelCheckResponse> CheckChannelInternal(string chatId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(chatId)) return new TelegramChannelCheckResponse(false, null, null, null, null, false, _localizer["config.channel.chat_id_required"].Value);
        var chat = await _telegram.GetChatAsync(chatId, ct);
        if (chat == null) return new TelegramChannelCheckResponse(false, null, null, null, null, false, _localizer["config.channel.not_found"].Value);
        var member = await _telegram.GetMyChatMemberAsync(chat.Id, ct);
        var canPost = member?.CanPostMessages ?? false;
        var ok = member != null && (member.Status is "administrator" or "creator") && canPost;
        var err = ok ? null : (member == null ? _localizer["config.channel.permissions_unknown"].Value : _localizer["config.channel.must_be_admin"].Value);
        return new TelegramChannelCheckResponse(ok, chat.Id, chat.Title, chat.Username, chat.Type, canPost, err);
    }

    private string? ValidateRequest(string name, string chatId, string tags, string cron, string tz, List<ProviderConfigDto> providers, List<string> ratings, int maxQueue)
    {
        if (string.IsNullOrWhiteSpace(name)) return _localizer["config.validation.name_required"].Value;
        if (string.IsNullOrWhiteSpace(chatId)) return _localizer["config.validation.chat_id_required"].Value;
        if (string.IsNullOrWhiteSpace(tags)) return _localizer["config.validation.tags_required"].Value;
        if (tags.Length > 2000) return _localizer["config.validation.tags_too_long"].Value;
        if (!CronHelper.IsValid(cron)) return _localizer["config.validation.invalid_cron"].Value;
        try { TimeZoneConverter.TZConvert.GetTimeZoneInfo(tz); } catch { return _localizer["config.validation.invalid_timezone"].Value; }
        if (providers == null || providers.Count == 0 || !providers.Any(p => p.Enabled)) return _localizer["config.validation.provider_required"].Value;
        if (ParseRatings(ratings).Count == 0) return _localizer["config.validation.rating_required"].Value;
        if (maxQueue < 1 || maxQueue > 1000) return _localizer["config.validation.max_queue_range"].Value;
        return null;
    }

    private async Task<AutopostConfig> LoadFull(Guid id, CancellationToken ct)
        => await _db.AutopostConfigs.Include(x => x.Providers).Include(x => x.Publications).FirstAsync(x => x.Id == id, ct);

    private AutoPostConfigResponse ToResponse(AutopostConfig c)
    {
        var now = _clock.Now;
        var queueCount = c.Publications?.Count(p => p.Status is PublicationStatus.Queued or PublicationStatus.Scheduled or PublicationStatus.Claimed or PublicationStatus.Sending or PublicationStatus.RetryWait or PublicationStatus.DeliveryUnknown) ?? 0;
        var error = StoredErrorFormatter.Format(_localizer, c.LastErrorCode, c.LastErrorMessage);
        return new AutoPostConfigResponse(
            c.Id, c.Name, c.Enabled, c.ArchivedAt?.ToString(), c.TelegramChatId, c.TelegramChatTitle, c.TelegramChatUsername,
            c.CronExpression, c.TimeZoneId, c.TagsQuery,
            c.AllowedRatings.Select(r => r.ToString()).ToList(),
            c.UnknownRatingPolicy.ToString(), c.ProviderStrategy.ToString(), c.PostsPerTick, c.MaxQueueSize, c.SearchPageCursor,
            c.LastSearchAt?.ToString(), c.LastPublishAt?.ToString(), error.Code, error.Message,
            c.CreatedAt.ToString(), c.UpdatedAt.ToString(),
            c.Providers.OrderBy(p => p.Priority).Select(p => new ProviderConfigDto(p.ProviderKey, p.Priority, p.Enabled)).ToList(),
            queueCount);
    }

    private static List<ImageRating> ParseRatings(IEnumerable<string> ratings)
    {
        var list = new List<ImageRating>();
        foreach (var r in ratings ?? [])
        {
            if (Enum.TryParse<ImageRating>(r, true, out var v)) list.Add(v);
        }
        return list.Count == 0 ? [ImageRating.General] : list.Distinct().ToList();
    }
    private static UnknownRatingPolicy ParseUnknownPolicy(string? s) => Enum.TryParse<UnknownRatingPolicy>(s, true, out var v) ? v : UnknownRatingPolicy.Reject;
    private static ProviderStrategy ParseStrategy(string? s) => Enum.TryParse<ProviderStrategy>(s, true, out var v) ? v : ProviderStrategy.Single;

    /// <summary>Free-text tag query to the token list the provider port expects.</summary>
    private static List<string> SplitTags(string? query)
        => string.IsNullOrWhiteSpace(query)
            ? []
            : query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static bool IsRatingAllowed(ImageRating rating, List<ImageRating> allowed, UnknownRatingPolicy policy)
    {
        if (rating == ImageRating.Unknown) return policy == UnknownRatingPolicy.Allow;
        return allowed.Contains(rating);
    }

    private AuditEvent Audit(string? userId, string action, string entityType, string? entityId, object? details)
        => new() { Id = Guid.NewGuid(), UserId = userId, Action = action, EntityType = entityType, EntityId = entityId, DetailsJson = details == null ? null : JsonSerializer.Serialize(details), CreatedAt = _clock.Now };

    private static bool IsUniqueViolation(DbUpdateException ex)
        => ex.InnerException?.Message.Contains("23505", StringComparison.OrdinalIgnoreCase) == true
           || ex.InnerException?.Message.Contains("duplicate key", StringComparison.OrdinalIgnoreCase) == true
           || ex.InnerException?.Message.Contains("UNIQUE constraint", StringComparison.OrdinalIgnoreCase) == true;

    private async Task SyncSchedulerForConfig(AutopostConfig config, CancellationToken ct)
    {
        var scheduler = await _schedulerFactory.GetScheduler(ct);
        await SyncSchedulerForConfig(config, scheduler, ct);
    }

    private async Task SyncSchedulerForConfig(AutopostConfig config, IScheduler scheduler, CancellationToken ct)
    {
        if (config.ArchivedAt != null || !config.Enabled)
        {
            await DeleteSchedulerForConfig(config.Id, ct);
            return;
        }
        try
        {
            var tz = TimeZoneConverter.TZConvert.GetTimeZoneInfo(config.TimeZoneId);
            var jobKey = new JobKey($"publish-{config.Id}", "autoposter");
            var triggerKey = new TriggerKey($"publish-trigger-{config.Id}", "autoposter");
            if (!await scheduler.CheckExists(jobKey, ct))
            {
                var job = JobBuilder.Create<PublishingJob>().WithIdentity(jobKey).UsingJobData("configId", config.Id.ToString()).StoreDurably().Build();
                await scheduler.AddJob(job, true, ct);
            }
            var trigger = TriggerBuilder.Create()
                .WithIdentity(triggerKey)
                .ForJob(jobKey)
                .WithCronSchedule(config.CronExpression, x => x.InTimeZone(tz).WithMisfireHandlingInstructionDoNothing())
                .UsingJobData("configId", config.Id.ToString())
                .Build();
            if (await scheduler.CheckExists(triggerKey, ct))
                await scheduler.RescheduleJob(triggerKey, trigger, ct);
            else
                await scheduler.ScheduleJob(trigger, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to sync scheduler for config {ConfigId}", config.Id);
        }
    }

    private async Task PauseSchedulerForConfig(Guid configId, CancellationToken ct)
    {
        try
        {
            var scheduler = await _schedulerFactory.GetScheduler(ct);
            await scheduler.PauseTrigger(new TriggerKey($"publish-trigger-{configId}", "autoposter"), ct);
        }
        catch { }
    }

    private async Task DeleteSchedulerForConfig(Guid configId, CancellationToken ct)
    {
        try
        {
            var scheduler = await _schedulerFactory.GetScheduler(ct);
            await scheduler.DeleteJob(new JobKey($"publish-{configId}", "autoposter"), ct);
        }
        catch { }
    }

    private async Task RescheduleQueuedAsync(AutopostConfig config, CancellationToken ct)
    {
        // Simple approach: recompute scheduled_at for queued/scheduled
        var pubs = await _db.Publications.Where(p => p.ConfigId == config.Id && (p.Status == PublicationStatus.Queued || p.Status == PublicationStatus.Scheduled)).OrderBy(p => p.ScheduledAt ?? p.CreatedAt).ToListAsync(ct);
        if (pubs.Count == 0) return;
        var tz = TimeZoneConverter.TZConvert.GetTimeZoneInfo(config.TimeZoneId);
        var cron = new CronExpression(config.CronExpression) { TimeZone = tz };
        var cursor = new DateTimeOffset(_clock.Now.ToDateTimeUtc(), TimeSpan.Zero);
        foreach (var p in pubs)
        {
            var next = cron.GetNextValidTimeAfter(cursor);
            if (next == null) break;
            p.ScheduledAt = Instant.FromDateTimeOffset(next.Value);
            p.Status = PublicationStatus.Scheduled;
            p.UpdatedAt = _clock.Now;
            cursor = next.Value;
        }
    }
}

// Placeholder job type referenced when creating triggers; actual jobs registered separately.
[DisallowConcurrentExecution]
public class QuartzJobPlaceholder : IJob
{
    public Task Execute(IJobExecutionContext context) => Task.CompletedTask;
}
