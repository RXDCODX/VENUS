using System.Security.Claims;
using Venera.Application.DTOs;
using Venera.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Venera.Api.Controllers;

[ApiController]
[Route("api/v1/configs")]
[Authorize]
public class ConfigsController : ControllerBase
{
    private readonly IConfigService _configs;
    private readonly IPublicationService _publications;

    public ConfigsController(IConfigService configs, IPublicationService publications)
    {
        _configs = configs;
        _publications = publications;
    }

    private string? UserId => User.FindFirstValue(ClaimTypes.NameIdentifier);

    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken ct) => Ok(await _configs.GetAllAsync(ct));

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var c = await _configs.GetByIdAsync(id, ct);
        return c == null ? NotFound() : Ok(c);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateAutoPostConfigRequest request, CancellationToken ct)
    {
        var result = await _configs.CreateAsync(request, UserId, ct);
        if (result.IsFailure) return Problem(result.Error?.Message, statusCode: result.Error?.Code == "conflict" ? 409 : 400, title: result.Error?.Code);
        return CreatedAtAction(nameof(Get), new { id = result.Value!.Id }, result.Value);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateAutoPostConfigRequest request, CancellationToken ct)
    {
        var result = await _configs.UpdateAsync(id, request, UserId, ct);
        if (result.IsFailure) return Problem(result.Error?.Message, statusCode: result.Error?.Code == "not_found" ? 404 : (result.Error?.Code == "conflict" ? 409 : 400), title: result.Error?.Code);
        return Ok(result.Value);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Archive(Guid id, CancellationToken ct)
    {
        var result = await _configs.ArchiveAsync(id, UserId, ct);
        return result.IsFailure ? Problem(result.Error?.Message, statusCode: 404) : NoContent();
    }

    [HttpPost("{id:guid}/enable")]
    public async Task<IActionResult> Enable(Guid id, CancellationToken ct)
    {
        var result = await _configs.EnableAsync(id, UserId, ct);
        return result.IsFailure ? Problem(result.Error?.Message, statusCode: result.Error?.Code == "not_found" ? 404 : 400, title: result.Error?.Code) : Ok(result.Value);
    }

    [HttpPost("{id:guid}/disable")]
    public async Task<IActionResult> Disable(Guid id, CancellationToken ct)
    {
        var result = await _configs.DisableAsync(id, UserId, ct);
        return result.IsFailure ? Problem(result.Error?.Message, statusCode: 404) : Ok(result.Value);
    }

    [HttpPost("{id:guid}/validate")]
    public async Task<IActionResult> Validate(Guid id, CancellationToken ct)
    {
        var c = await _configs.GetByIdAsync(id, ct);
        if (c == null) return NotFound();
        var check = await _configs.ValidateChannelAsync(c.TelegramChatId, ct);
        return Ok(check.Value);
    }

    [HttpPost("search-test")]
    public async Task<IActionResult> SearchTest([FromBody] SearchTestRequest request, CancellationToken ct)
    {
        var result = await _configs.SearchTestAsync(request, ct);
        return Ok(result.Value);
    }

    [HttpGet("{id:guid}/queue")]
    public async Task<IActionResult> Queue(Guid id, [FromQuery] int skip = 0, [FromQuery] int take = 50, CancellationToken ct = default)
        => Ok(await _publications.GetQueueAsync(id, skip, take, ct));

    [HttpGet("{id:guid}/publications")]
    public async Task<IActionResult> Publications(Guid id, [FromQuery] int skip = 0, [FromQuery] int take = 50, CancellationToken ct = default)
        => Ok(await _publications.GetHistoryAsync(id, skip, take, ct));
}
