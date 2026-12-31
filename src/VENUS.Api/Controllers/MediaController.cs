using VENUS.Application.Matoi;
using VENUS.Common.Localization;
using VENUS.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace VENUS.Api.Controllers;

[ApiController]
[Route("api/v1/media")]
[Authorize]
public class MediaController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IMatoiClient _matoi;
    private readonly IStringLocalizer<Messages> _localizer;

    public MediaController(AppDbContext db, IMatoiClient matoi, IStringLocalizer<Messages> localizer)
    {
        _db = db; _matoi = matoi; _localizer = localizer;
    }

    [HttpGet("preview/{candidateId:guid}")]
    public async Task<IActionResult> Preview(Guid candidateId, CancellationToken ct)
    {
        var candidate = await _db.PostCandidates.AsNoTracking().FirstOrDefaultAsync(c => c.Id == candidateId, ct);
        if (candidate == null) return NotFound();

        // MatoiFileUrl is only populated on historical rows; new rows carry the Matoi-proxied URL in FileUrl,
        // so both come before the upstream SampleUrl, which often points at an unreachable CDN.
        var url = candidate.PreviewUrl ?? candidate.MatoiFileUrl ?? candidate.FileUrl ?? candidate.SampleUrl;
        if (string.IsNullOrWhiteSpace(url)) return NotFound(_localizer["media.no_preview_url"].Value);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return BadRequest(_localizer["media.invalid_preview_url"].Value);

        var result = await _matoi.OpenMediaAsync(uri, 5 * 1024 * 1024, ct);
        if (!result.Success || result.Stream == null)
        {
            if (result.ErrorCode == "too_large") return StatusCode(502, _localizer["media.content_too_large"].Value);
            var message = _localizer["media.fetch_failed"].Value;
            if (!string.IsNullOrWhiteSpace(result.ErrorMessage) && !string.Equals(result.ErrorMessage, "HTTP error", StringComparison.OrdinalIgnoreCase))
                message = $"{message}: {result.ErrorMessage}";
            else if (!string.IsNullOrWhiteSpace(result.ErrorCode))
                message = $"{message}: HTTP {result.ErrorCode}";
            return StatusCode(502, message);
        }

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Cache-Control"] = "private, max-age=86400";
        var contentType = result.ContentType ?? "image/jpeg";
        return File(result.Stream, contentType);
    }
}
