using VENUS.Application.Matoi;
using VENUS.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VENUS.Api.Controllers;

[ApiController]
[Route("api/v1/media")]
[Authorize]
public class MediaController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IMatoiClient _matoi;

    public MediaController(AppDbContext db, IMatoiClient matoi)
    {
        _db = db; _matoi = matoi;
    }

    [HttpGet("preview/{candidateId:guid}")]
    public async Task<IActionResult> Preview(Guid candidateId, CancellationToken ct)
    {
        var candidate = await _db.PostCandidates.AsNoTracking().FirstOrDefaultAsync(c => c.Id == candidateId, ct);
        if (candidate == null) return NotFound();

        // MatoiFileUrl is only populated on historical rows; new rows carry the Matoi-proxied URL in FileUrl,
        // so both come before the upstream SampleUrl, which often points at an unreachable CDN.
        var url = candidate.PreviewUrl ?? candidate.MatoiFileUrl ?? candidate.FileUrl ?? candidate.SampleUrl;
        if (string.IsNullOrWhiteSpace(url)) return NotFound("No preview URL");
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return BadRequest("Invalid preview URL");

        var result = await _matoi.OpenMediaAsync(uri, 5 * 1024 * 1024, ct);
        if (!result.Success || result.Stream == null) return StatusCode(502, result.ErrorMessage ?? "Failed to fetch preview");

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Cache-Control"] = "private, max-age=86400";
        var contentType = result.ContentType ?? "image/jpeg";
        return File(result.Stream, contentType);
    }
}
