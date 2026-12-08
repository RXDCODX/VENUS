using VENUS.Application.Providers;
using VENUS.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Quartz;

namespace VENUS.Api.Controllers;

[ApiController]
[Route("api/v1")]
public class SystemController : ControllerBase
{
    private readonly IPublicationService _publications;
    private readonly ISchedulerFactory _schedulerFactory;
    private readonly IProviderRegistry _registry;

    public SystemController(
        IPublicationService publications,
        ISchedulerFactory schedulerFactory,
        IProviderRegistry registry)
    {
        _publications = publications;
        _schedulerFactory = schedulerFactory;
        _registry = registry;
    }

    [HttpGet("dashboard/stats")]
    [Authorize]
    public async Task<IActionResult> Dashboard(CancellationToken ct)
    {
        var stats = await _publications.GetDashboardStatsAsync(ct);
        try
        {
            var sched = await _schedulerFactory.GetScheduler(ct);
            stats.ComponentHealth["quartz"] = sched.IsStarted ? "ok" : "stopped";
        }
        catch { stats.ComponentHealth["quartz"] = "error"; }
        return Ok(stats);
    }

    [HttpPost("cron/preview")]
    [Authorize]
    public IActionResult CronPreview([FromBody] CronPreviewRequest req)
    {
        var count = req.Count <= 0 ? 5 : Math.Min(req.Count, 20);
        var list = CronHelper.GetNextOccurrences(req.Expression ?? "", req.TimeZone ?? "UTC", count);
        return Ok(new { occurrences = list.Select(x => x.ToString("o")).ToList() });
    }

    [HttpGet("timezones")]
    [Authorize]
    public IActionResult TimeZones()
    {
        // Return IANA-ish list (common ones) - full list can be large; include all from TZConvert
        var zones = TimeZoneConverter.TZConvert.KnownIanaTimeZoneNames.OrderBy(x => x).ToList();
        return Ok(zones);
    }

    /// <summary>
    /// Lists the providers the application knows about. The list is served from the provider registry, so
    /// <c>ProviderCatalog</c> remains the only place where providers are enumerated.
    /// </summary>
    [HttpGet("providers")]
    [Authorize]
    public IActionResult Providers()
    {
        var providers = _registry.Descriptors
            .OrderBy(d => d.Has(ProviderCapabilities.LegacyKey))
            .ThenBy(d => d.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Select(d => new
            {
                key = d.Key,
                name = d.DisplayName,
                requiresAuth = d.Policy.RequiresAuth,
                family = d.Family.ToString(),
                capabilities = Enum.GetValues<ProviderCapabilities>()
                    .Where(flag => flag != ProviderCapabilities.None && d.Has(flag))
                    .Select(flag => flag.ToString().ToLowerInvariant())
                    .OrderBy(flag => flag, StringComparer.Ordinal)
                    .ToList(),
                supportsCharacterSearch = d.Has(ProviderCapabilities.CharacterTagSearch),
                defaultLimit = d.Policy.DefaultLimit,
                maxLimit = d.Policy.MaxLimit,
                mediaMode = d.Policy.MediaMode.ToString(),
                legacy = d.Has(ProviderCapabilities.LegacyKey),
            })
            .ToList();

        return Ok(providers);
    }

    public record CronPreviewRequest(string Expression, string TimeZone, int Count);
}
