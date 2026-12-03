using System.Security.Claims;
using Venera.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Venera.Api.Controllers;

[ApiController]
[Route("api/v1")]
[Authorize]
public class PublicationsController : ControllerBase
{
    private readonly IPublicationService _publications;
    public PublicationsController(IPublicationService publications) => _publications = publications;
    private string? UserId => User.FindFirstValue(ClaimTypes.NameIdentifier);

    [HttpGet("publications/{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var p = await _publications.GetByIdAsync(id, ct);
        return p == null ? NotFound() : Ok(p);
    }

    [HttpPost("publications/{id:guid}/retry")]
    public async Task<IActionResult> Retry(Guid id, CancellationToken ct)
    {
        var r = await _publications.RetryAsync(id, UserId, ct);
        return r.IsFailure ? Problem(r.Error?.Message, statusCode: r.Error?.Code == "not_found" ? 404 : 400) : Ok(new { ok = true });
    }

    [HttpPost("publications/{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct)
    {
        var r = await _publications.CancelAsync(id, UserId, ct);
        return r.IsFailure ? Problem(r.Error?.Message, statusCode: r.Error?.Code == "not_found" ? 404 : 400) : Ok(new { ok = true });
    }

    public record ResolveUnknownRequest(string Action, string? MessageId);
    [HttpPost("publications/{id:guid}/resolve-unknown")]
    public async Task<IActionResult> ResolveUnknown(Guid id, [FromBody] ResolveUnknownRequest req, CancellationToken ct)
    {
        var r = await _publications.ResolveUnknownAsync(id, req.Action, req.MessageId, UserId, ct);
        return r.IsFailure ? Problem(r.Error?.Message, statusCode: r.Error?.Code == "not_found" ? 404 : 400) : Ok(new { ok = true });
    }

    [HttpGet("queue")]
    public async Task<IActionResult> GlobalQueue([FromQuery] Guid? configId, [FromQuery] int skip = 0, [FromQuery] int take = 50, CancellationToken ct = default)
        => Ok(await _publications.GetQueueAsync(configId, skip, take, ct));

    [HttpGet("history")]
    public async Task<IActionResult> GlobalHistory([FromQuery] Guid? configId, [FromQuery] int skip = 0, [FromQuery] int take = 50, CancellationToken ct = default)
        => Ok(await _publications.GetHistoryAsync(configId, skip, take, ct));
}
