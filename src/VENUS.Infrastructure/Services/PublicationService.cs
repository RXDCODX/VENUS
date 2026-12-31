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
using VENUS.Infrastructure.Providers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using NodaTime;
using Npgsql;
using Quartz;
using AppClock = VENUS.Common.IClock;

namespace VENUS.Infrastructure.Services;

public sealed class PublicationService : IPublicationService
{
    private readonly AppDbContext _db;
    private readonly AppClock _clock;
    private readonly IProviderRegistry _registry;
    private readonly IMediaFetcher _mediaFetcher;
    private readonly ITelegramClient _telegram;
    private readonly ILogger<PublicationService> _logger;
    private readonly IConfiguration _config;
    private readonly IStringLocalizer<Messages> _localizer;
    private readonly string _instanceId;

    public PublicationService(AppDbContext db, AppClock clock, IProviderRegistry registry, IMediaFetcher mediaFetcher, ITelegramClient telegram, ILogger<PublicationService> logger, IConfiguration config, IStringLocalizer<Messages> localizer)
    {
        _db = db; _clock = clock; _registry = registry; _mediaFetcher = mediaFetcher; _telegram = telegram; _logger = logger; _config = config; _localizer = localizer;
        _instanceId = config["APP:INSTANCE_ID"] is { Length: > 0 } id ? id : Environment.MachineName + "-" + Environment.ProcessId;
    }

    public async Task<List<PublicationResponse>> GetQueueAsync(Guid? configId, int skip, int take, CancellationToken ct = default)
    {
        var q = _db.Publications.AsNoTracking()
            .Include(p => p.Candidate)
            .Where(p => p.Status != PublicationStatus.Published && p.Status != PublicationStatus.Cancelled && p.Status != PublicationStatus.FailedPermanent);
        if (configId.HasValue) q = q.Where(p => p.ConfigId == configId.Value);
        var list = await q.OrderBy(p => p.ScheduledAt ?? p.CreatedAt).ThenBy(p => p.Id).Skip(skip).Take(Math.Clamp(take, 1, 200)).ToListAsync(ct);
        return list.Select(ToResponse).ToList();
    }

    public async Task<List<PublicationResponse>> GetHistoryAsync(Guid? configId, int skip, int take, CancellationToken ct = default)
    {
        var q = _db.Publications.AsNoTracking().Include(p => p.Candidate)
            .Where(p => p.Status == PublicationStatus.Published || p.Status == PublicationStatus.Cancelled || p.Status == PublicationStatus.FailedPermanent);
        if (configId.HasValue) q = q.Where(p => p.ConfigId == configId.Value);
        var list = await q.OrderByDescending(p => p.PublishedAt ?? p.UpdatedAt).Skip(skip).Take(Math.Clamp(take, 1, 200)).ToListAsync(ct);
        return list.Select(ToResponse).ToList();
    }

    public async Task<PublicationResponse?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var p = await _db.Publications.AsNoTracking().Include(x => x.Candidate).FirstOrDefaultAsync(x => x.Id == id, ct);
        return p == null ? null : ToResponse(p);
    }

    public async Task<Result> CancelAsync(Guid id, string? userId, CancellationToken ct = default)
    {
        var p = await _db.Publications.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p == null) return Result.Fail("not_found", _localizer["publication.not_found"].Value);
        if (p.Status is PublicationStatus.Published or PublicationStatus.Sending or PublicationStatus.Claimed)
            return Result.Fail("invalid_state", _localizer["publication.cannot_cancel"].Value);
        p.Status = PublicationStatus.Cancelled;
        p.UpdatedAt = _clock.Now;
        _db.AuditEvents.Add(Audit(userId, "publication.cancel", "publication", id.ToString(), null));
        await _db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    public async Task<Result> RetryAsync(Guid id, string? userId, CancellationToken ct = default)
    {
        var p = await _db.Publications.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p == null) return Result.Fail("not_found", _localizer["publication.not_found"].Value);
        if (p.Status is not (PublicationStatus.FailedPermanent or PublicationStatus.DeliveryUnknown or PublicationStatus.RetryWait))
            return Result.Fail("invalid_state", _localizer["publication.not_retryable"].Value);
        p.Status = PublicationStatus.Scheduled;
        p.NextAttemptAt = null;
        p.UpdatedAt = _clock.Now;
        _db.AuditEvents.Add(Audit(userId, "publication.retry", "publication", id.ToString(), null));
        await _db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    public async Task<Result> ResolveUnknownAsync(Guid id, string action, string? messageId, string? userId, CancellationToken ct = default)
    {
        var p = await _db.Publications.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p == null) return Result.Fail("not_found", _localizer["publication.not_found"].Value);
        if (p.Status != PublicationStatus.DeliveryUnknown) return Result.Fail("invalid_state", _localizer["publication.not_delivery_unknown"].Value);
        switch (action?.ToLowerInvariant())
        {
            case "mark_published":
                p.Status = PublicationStatus.Published;
                p.TelegramMessageId = messageId ?? p.TelegramMessageId;
                p.PublishedAt = _clock.Now;
                break;
            case "cancel":
                p.Status = PublicationStatus.Cancelled;
                break;
            case "retry_once":
                p.Status = PublicationStatus.Scheduled;
                p.NextAttemptAt = _clock.Now;
                break;
            default:
                return Result.Fail("validation_error", _localizer["publication.unknown_action"].Value);
        }
        p.UpdatedAt = _clock.Now;
        _db.AuditEvents.Add(Audit(userId, "publication.resolve_unknown", "publication", id.ToString(), new { action, messageId }));
        await _db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    public async Task<DashboardStatsResponse> GetDashboardStatsAsync(CancellationToken ct = default)
    {
        var now = _clock.Now;
        var dayAgo = now - Duration.FromHours(24);
        var activeConfigs = await _db.AutopostConfigs.CountAsync(c => c.Enabled && c.ArchivedAt == null, ct);
        var queued = await _db.Publications.CountAsync(p => p.Status == PublicationStatus.Queued || p.Status == PublicationStatus.Scheduled || p.Status == PublicationStatus.RetryWait || p.Status == PublicationStatus.Claimed || p.Status == PublicationStatus.Sending, ct);
        var published24 = await _db.Publications.CountAsync(p => p.Status == PublicationStatus.Published && p.PublishedAt >= dayAgo, ct);
        var failed24 = await _db.Publications.CountAsync(p => p.Status == PublicationStatus.FailedPermanent && p.UpdatedAt >= dayAgo, ct);
        var unknown = await _db.Publications.CountAsync(p => p.Status == PublicationStatus.DeliveryUnknown, ct);
        var last = await _db.Publications.Where(p => p.Status == PublicationStatus.Published).OrderByDescending(p => p.PublishedAt).Select(p => p.PublishedAt).FirstOrDefaultAsync(ct);
        var health = new Dictionary<string, string>
        {
            ["database"] = "ok",
            ["quartz"] = "unknown",
            ["matoi"] = "unknown",
            ["telegram"] = string.IsNullOrWhiteSpace(_config["TELEGRAM:BOTTOKEN"]) ? "not_configured" : "configured",
            ["redis"] = "unknown"
        };
        return new DashboardStatsResponse(activeConfigs, queued, published24, failed24, unknown, last?.ToString(), health);
    }

    public async Task<int> RunDiscoveryAsync(Guid configId, CancellationToken ct = default)
    {
        var config = await _db.AutopostConfigs.Include(c => c.Providers).FirstOrDefaultAsync(c => c.Id == configId, ct);
        if (config == null || !config.Enabled || config.ArchivedAt != null) return 0;

        var activeQueue = await _db.Publications.CountAsync(p => p.ConfigId == config.Id && (p.Status == PublicationStatus.Queued || p.Status == PublicationStatus.Scheduled || p.Status == PublicationStatus.RetryWait || p.Status == PublicationStatus.Claimed || p.Status == PublicationStatus.Sending), ct);
        if (activeQueue >= config.MaxQueueSize) return 0;

        var providers = config.Providers.Where(p => p.Enabled).OrderBy(p => p.Priority).Select(p => p.ProviderKey).ToList();
        if (providers.Count == 0) return 0;

        var created = 0;
        var page = config.SearchPageCursor <= 0 ? 1 : config.SearchPageCursor;
        var tags = SplitTags(config.TagsQuery);
        var allowedRatings = config.AllowedRatings.ToHashSet();
        foreach (var provider in providers)
        {
            // A configured key without a registered adapter is reported once per run and then skipped, not fatal.
            if (!_registry.Contains(provider))
            {
                _logger.LogWarning("Provider key '{ProviderKey}' is not registered in the provider catalog; skipping it", provider);
                await UpsertProviderHealth(provider, false, StoredErrorCodes.ProviderNotRegistered, null, null, ct);
                continue;
            }

            var query = new ProviderQuery(tags, 20, $"page:{page}", false, allowedRatings, config.UnknownRatingPolicy);
            var search = await _registry.Get(provider).SearchAsync(query, ct);
            if (search.State == ProviderSearchState.RateLimited)
            {
                await UpsertProviderHealth(provider, false, StoredErrorCodes.RateLimited, search.ErrorMessage, search.RetryAfterSeconds, ct);
                continue;
            }
            if (search.State == ProviderSearchState.Unauthorized)
            {
                await UpsertProviderHealth(provider, false, StoredErrorCodes.Unauthorized, search.ErrorMessage, null, ct);
                break;
            }
            if (search.State != ProviderSearchState.Success)
            {
                await UpsertProviderHealth(provider, false, StoredErrorCodes.ForProviderState(search.State), search.ErrorMessage, null, ct);
                continue;
            }

            await UpsertProviderHealth(provider, true, null, null, null, ct);
            foreach (var post in search.Posts)
            {
                if (created + activeQueue >= config.MaxQueueSize) break;

                var mapped = ProviderPostMapper.ToCandidate(post, _clock.Now);
                if (mapped is null) continue;
                if (!IsRatingAllowed(mapped.RatingNormalized, config.AllowedRatings, config.UnknownRatingPolicy)) continue;

                var candidate = await _db.PostCandidates.FirstOrDefaultAsync(c => c.ProviderKey == mapped.ProviderKey && c.ExternalPostId == mapped.ExternalPostId, ct);
                if (candidate == null)
                {
                    candidate = mapped;
                    _db.PostCandidates.Add(candidate);
                }
                else
                {
                    candidate.LastSeenAt = _clock.Now;
                }

                var exists = await _db.Publications.AnyAsync(p => p.ConfigId == config.Id && p.CandidateId == candidate.Id, ct);
                if (exists) continue;

                var scheduled = await ComputeNextSlotAsync(config, ct);
                var pub = new Publication
                {
                    Id = Guid.NewGuid(),
                    ConfigId = config.Id,
                    CandidateId = candidate.Id,
                    Status = PublicationStatus.Scheduled,
                    ScheduledAt = scheduled,
                    TelegramChatId = config.TelegramChatId,
                    AttemptCount = 0,
                    CreatedAt = _clock.Now,
                    UpdatedAt = _clock.Now
                };
                _db.Publications.Add(pub);
                created++;
            }
            if (created > 0) break; // priority failover - got results
        }

        config.SearchPageCursor = page + 1;
        config.LastSearchAt = _clock.Now;
        config.LastErrorCode = created == 0 ? StoredErrorCodes.NoResults : null;
        config.LastErrorMessage = null;
        try { await _db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex)
        {
            _logger.LogDebug(ex, "Discovery save conflict (dedup), continuing");
        }
        return created;
    }

    public async Task<bool> PublishDueAsync(CancellationToken ct = default)
    {
        // Atomic claim via raw SQL + SKIP LOCKED
        var now = _clock.Now;
        var leaseUntil = now + Duration.FromMinutes(2);
        var conn = _db.Database.GetDbConnection();
        await _db.Database.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        Guid? pubId = null;
        try
        {
            await using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = (NpgsqlTransaction)tx;
                cmd.CommandText = @"
WITH cte AS (
  SELECT p.id
  FROM publication p
  JOIN autopost_config c ON c.id = p.config_id
  WHERE p.status IN ('Scheduled','RetryWait')
    AND c.enabled = true AND c.archived_at IS NULL
    AND (p.scheduled_at IS NULL OR p.scheduled_at <= @now)
    AND (p.next_attempt_at IS NULL OR p.next_attempt_at <= @now)
  ORDER BY p.scheduled_at NULLS FIRST, p.id
  FOR UPDATE SKIP LOCKED
  LIMIT 1
)
UPDATE publication p
SET status = 'Claimed', claimed_at = @now, claimed_by = @instance, lease_until = @lease, updated_at = @now
FROM cte WHERE p.id = cte.id
RETURNING p.id;";
                cmd.Parameters.Add(new NpgsqlParameter("now", now.ToDateTimeUtc()));
                cmd.Parameters.Add(new NpgsqlParameter("lease", leaseUntil.ToDateTimeUtc()));
                cmd.Parameters.Add(new NpgsqlParameter("instance", _instanceId));
                var result = await cmd.ExecuteScalarAsync(ct);
                if (result is Guid g) pubId = g;
            }
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }

        if (pubId == null) return false;
        await SendClaimedAsync(pubId.Value, ct);
        return true;
    }

    private async Task SendClaimedAsync(Guid pubId, CancellationToken ct)
    {
        var pub = await _db.Publications.Include(p => p.Candidate).Include(p => p.Config).FirstOrDefaultAsync(p => p.Id == pubId, ct);
        if (pub == null) return;
        // Check send window
        var minInterval = Duration.FromSeconds(_config.GetValue<int?>("TELEGRAM:MINSENDINTERVALSECONDS") ?? 3);
        var chatKey = $"chat:{pub.TelegramChatId ?? pub.Config?.TelegramChatId}";
        var win = await _db.SendWindows.FirstOrDefaultAsync(w => w.Key == chatKey, ct);
        var now = _clock.Now;
        if (win != null && win.NextAllowedAt > now)
        {
            // not allowed yet - reschedule
            pub.Status = PublicationStatus.Scheduled;
            pub.ScheduledAt = win.NextAllowedAt;
            pub.UpdatedAt = now;
            await _db.SaveChangesAsync(ct);
            return;
        }

        var attemptNo = pub.AttemptCount + 1;
        var attempt = new PublicationAttempt
        {
            Id = Guid.NewGuid(),
            PublicationId = pub.Id,
            AttemptNumber = attemptNo,
            StartedAt = now,
            Status = AttemptStatus.Sending,
            RequestId = Guid.NewGuid().ToString("N")
        };
        pub.Status = PublicationStatus.Sending;
        pub.AttemptCount = attemptNo;
        pub.UpdatedAt = now;
        _db.PublicationAttempts.Add(attempt);
        await _db.SaveChangesAsync(ct);

        // Download media
        var fileUrl = pub.Candidate?.MatoiFileUrl ?? pub.Candidate?.FileUrl ?? pub.Candidate?.SampleUrl;
        if (string.IsNullOrWhiteSpace(fileUrl))
        {
            await FinalizeAttempt(pub, attempt, false, null, new TelegramErrorInfo(TelegramErrorCategory.BadMedia, null, "no_url", null, null, false), ct);
            return;
        }

        Uri uri;
        try { uri = new Uri(fileUrl, UriKind.Absolute); } catch { await FinalizeAttempt(pub, attempt, false, null, new TelegramErrorInfo(TelegramErrorCategory.BadMedia, null, "bad_url", null, null, false), ct); return; }

        TelegramSendResult sendResult;
        try
        {
            var maxBytes = _config.GetValue<long?>("MEDIA:MAXBYTES") ?? 10_485_760;
            using var media = await _mediaFetcher.OpenAsync(uri, MediaLimits.ImageOnly(maxBytes), ct);
            if (!media.Success || media.Stream == null)
            {
                await FinalizeAttempt(pub, attempt, false, null, new TelegramErrorInfo(TelegramErrorCategory.BadMedia, null, media.ErrorCode, media.ErrorMessage, null, true), ct);
                return;
            }
            var caption = (pub.Candidate?.Tags?.Count ?? 0) > 0 ? string.Join(" ", pub.Candidate!.Tags.Take(10).Select(t => "#" + t.Replace("-", "_").Replace(" ", "_"))) : null;
            sendResult = await _telegram.SendPhotoAsync(pub.TelegramChatId ?? pub.Config?.TelegramChatId ?? "", media.Stream, pub.Candidate?.FileName ?? "image.jpg", caption, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error during send for publication {PublicationId}", pub.Id);
            sendResult = new TelegramSendResult(false, null, new TelegramErrorInfo(TelegramErrorCategory.Temporary, null, "exception", ex.Message, null, true));
        }

        // update send window
        var nextAllowed = _clock.Now + minInterval;
        if (sendResult.Error?.RetryAfterSeconds is int ra && ra > 0)
            nextAllowed = _clock.Now + Duration.FromSeconds(ra + 1);
        if (win == null) { win = new SendWindow { Key = chatKey, NextAllowedAt = nextAllowed }; _db.SendWindows.Add(win); }
        else if (nextAllowed > win.NextAllowedAt) win.NextAllowedAt = nextAllowed;

        await FinalizeAttempt(pub, attempt, sendResult.Success, sendResult.MessageId, sendResult.Error, ct);
    }

    private async Task FinalizeAttempt(Publication pub, PublicationAttempt attempt, bool success, string? messageId, TelegramErrorInfo? error, CancellationToken ct)
    {
        var now = _clock.Now;
        var errorCode = error is null ? null : StoredErrorCodes.ForTelegramCategory(error.Category);
        var rawDetail = RawDetail(error);
        attempt.FinishedAt = now;
        attempt.TelegramMessageId = messageId;
        attempt.HttpStatus = error?.HttpStatus;
        attempt.TelegramErrorCode = errorCode;
        attempt.RetryAfterSeconds = error?.RetryAfterSeconds;
        attempt.ErrorMessage = rawDetail;

        if (success)
        {
            attempt.Status = AttemptStatus.Succeeded;
            pub.Status = PublicationStatus.Published;
            pub.PublishedAt = now;
            pub.TelegramMessageId = messageId;
            pub.LastErrorCode = null;
            pub.LastErrorMessage = null;
            if (pub.Candidate != null) pub.Candidate.Status = CandidateStatus.Published;
            if (pub.Config != null) pub.Config.LastPublishAt = now;
        }
        else if (error?.Category == TelegramErrorCategory.UnknownDelivery)
        {
            attempt.Status = AttemptStatus.Unknown;
            pub.Status = PublicationStatus.DeliveryUnknown;
            pub.LastErrorCode = errorCode ?? StoredErrorCodes.TelegramUnknownDelivery;
            pub.LastErrorMessage = rawDetail;
        }
        else if (error?.Retryable == true && pub.AttemptCount < 5)
        {
            attempt.Status = AttemptStatus.Failed;
            pub.Status = PublicationStatus.RetryWait;
            var delaySeconds = error.RetryAfterSeconds ?? (int)Math.Min(600, 30 * Math.Pow(2, pub.AttemptCount - 1));
            delaySeconds += Random.Shared.Next(0, 5);
            pub.NextAttemptAt = now + Duration.FromSeconds(delaySeconds);
            pub.LastErrorCode = errorCode ?? StoredErrorCodes.TelegramUnknown;
            pub.LastErrorMessage = rawDetail;
        }
        else
        {
            attempt.Status = AttemptStatus.Failed;
            pub.Status = PublicationStatus.FailedPermanent;
            pub.LastErrorCode = errorCode ?? StoredErrorCodes.PublishingFailed;
            pub.LastErrorMessage = rawDetail;
        }

        pub.ClaimedAt = null;
        pub.ClaimedBy = null;
        pub.LeaseUntil = null;
        pub.UpdatedAt = now;
        await _db.SaveChangesAsync(ct);
    }

    public async Task<int> RecoverLeasesAsync(CancellationToken ct = default)
    {
        var now = _clock.Now;
        var nowUtc = now.ToDateTimeUtc();
        var recovered = 0;

        // Claimed with expired lease and not sending -> reschedule
        var claimed = await _db.Publications.Where(p => p.Status == PublicationStatus.Claimed && p.LeaseUntil != null && p.LeaseUntil < now).ToListAsync(ct);
        foreach (var p in claimed)
        {
            p.Status = PublicationStatus.Scheduled;
            p.ClaimedAt = null; p.ClaimedBy = null; p.LeaseUntil = null; p.UpdatedAt = now;
            recovered++;
        }

        // Sending with expired lease -> delivery unknown
        var sending = await _db.Publications.Where(p => p.Status == PublicationStatus.Sending && p.LeaseUntil != null && p.LeaseUntil < now).ToListAsync(ct);
        foreach (var p in sending)
        {
            p.Status = PublicationStatus.DeliveryUnknown;
            p.LastErrorCode = StoredErrorCodes.LeaseExpired;
            p.LastErrorMessage = null;
            p.ClaimedAt = null; p.ClaimedBy = null; p.LeaseUntil = null; p.UpdatedAt = now;
            recovered++;
        }

        if (recovered > 0) await _db.SaveChangesAsync(ct);
        return recovered;
    }

    private async Task<Instant> ComputeNextSlotAsync(AutopostConfig config, CancellationToken ct)
    {
        try
        {
            var tz = TimeZoneConverter.TZConvert.GetTimeZoneInfo(config.TimeZoneId);
            var cron = new CronExpression(config.CronExpression) { TimeZone = tz };
            var maxScheduled = await _db.Publications
                .Where(p => p.ConfigId == config.Id && (p.Status == PublicationStatus.Queued || p.Status == PublicationStatus.Scheduled))
                .MaxAsync(p => (Instant?)p.ScheduledAt, ct);
            var baseTime = maxScheduled.HasValue && maxScheduled.Value > _clock.Now ? maxScheduled.Value : _clock.Now;
            var next = cron.GetNextValidTimeAfter(new DateTimeOffset(baseTime.ToDateTimeUtc(), TimeSpan.Zero));
            return next.HasValue ? Instant.FromDateTimeOffset(next.Value) : _clock.Now + Duration.FromHours(1);
        }
        catch
        {
            return _clock.Now + Duration.FromHours(1);
        }
    }

    private async Task UpsertProviderHealth(string provider, bool success, string? code, string? message, int? cooldownSeconds, CancellationToken ct)
    {
        var h = await _db.ProviderHealths.FirstOrDefaultAsync(x => x.ProviderKey == provider, ct);
        var now = _clock.Now;
        if (h == null)
        {
            h = new ProviderHealth { ProviderKey = provider };
            _db.ProviderHealths.Add(h);
        }
        if (success)
        {
            h.LastSuccessAt = now;
            h.ConsecutiveFailures = 0;
            h.CooldownUntil = null;
            h.LastErrorCode = null;
            h.LastErrorMessage = null;
        }
        else
        {
            h.LastFailureAt = now;
            h.ConsecutiveFailures++;
            h.LastErrorCode = code;
            h.LastErrorMessage = message;
            if (cooldownSeconds.HasValue) h.CooldownUntil = now + Duration.FromSeconds(cooldownSeconds.Value);
            else if (h.ConsecutiveFailures >= 5) h.CooldownUntil = now + Duration.FromMinutes(10);
        }
    }

    private static bool IsRatingAllowed(ImageRating rating, List<ImageRating> allowed, UnknownRatingPolicy policy)
    {
        if (rating == ImageRating.Unknown) return policy == UnknownRatingPolicy.Allow;
        return allowed.Contains(rating);
    }

    /// <summary>Free-text tag query to the token list the provider port expects.</summary>
    private static List<string> SplitTags(string? query)
        => string.IsNullOrWhiteSpace(query)
            ? []
            : query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private AuditEvent Audit(string? userId, string action, string entityType, string? entityId, object? details)
        => new() { Id = Guid.NewGuid(), UserId = userId, Action = action, EntityType = entityType, EntityId = entityId, DetailsJson = details == null ? null : JsonSerializer.Serialize(details), CreatedAt = _clock.Now };

    internal static string? RawDetail(TelegramErrorInfo? error)
    {
        if (error is null) return null;
        if (!string.IsNullOrWhiteSpace(error.Description) && !StoredErrorClassifier.IsKnownFixedMessage(error.Description))
            return error.Description.Trim();
        if (!string.IsNullOrWhiteSpace(error.Code) && !StoredErrorClassifier.IsInternalCode(error.Code))
            return error.Code.Trim();
        return null;
    }

    private PublicationResponse ToResponse(Publication p)
    {
        var c = p.Candidate;
        var error = StoredErrorFormatter.Format(_localizer, p.LastErrorCode, p.LastErrorMessage);
        return new PublicationResponse(
            p.Id, p.ConfigId, p.CandidateId, p.Status.ToString(),
            p.ScheduledAt?.ToString(), p.PublishedAt?.ToString(), p.TelegramMessageId,
            p.AttemptCount, p.NextAttemptAt?.ToString(), error.Code, error.Message,
            c?.ProviderKey ?? "", c?.ExternalPostId ?? "", c?.PreviewUrl ?? c?.SampleUrl, c?.FileUrl ?? c?.MatoiFileUrl,
            c?.RatingNormalized.ToString(), c?.SourceUrl, p.CreatedAt.ToString());
    }
}
