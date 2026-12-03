using Venera.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Quartz;

namespace Venera.Api.Controllers;

[ApiController]
[Route("api/v1")]
public class SystemController : ControllerBase
{
    private readonly IPublicationService _publications;
    private readonly ISchedulerFactory _schedulerFactory;

    public SystemController(IPublicationService publications, ISchedulerFactory schedulerFactory)
    {
        _publications = publications;
        _schedulerFactory = schedulerFactory;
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

    [HttpGet("providers")]
    [Authorize]
    public IActionResult Providers()
    {
        // Common Booru providers supported via Matoi (illustrative list)
        var providers = new[]
        {
            new { key = "danbooru", name = "Danbooru", requiresAuth = false },
            new { key = "gelbooru", name = "Gelbooru", requiresAuth = false },
            new { key = "safebooru", name = "Safebooru", requiresAuth = false },
            new { key = "yandere", name = "Yande.re", requiresAuth = false },
            new { key = "konachan", name = "Konachan", requiresAuth = false },
            new { key = "rule34", name = "Rule34", requiresAuth = false },
            new { key = "e621", name = "e621", requiresAuth = false },
            new { key = "realbooru", name = "Realbooru", requiresAuth = false },
        };
        return Ok(providers);
    }

    public record CronPreviewRequest(string Expression, string TimeZone, int Count);
}
