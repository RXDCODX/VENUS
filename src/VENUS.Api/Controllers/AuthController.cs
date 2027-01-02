using System.Security.Claims;
using VENUS.Api.Auth;
using VENUS.Common.Localization;
using VENUS.Infrastructure.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;

namespace VENUS.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public class AuthController : ControllerBase
{
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IAntiforgery _antiforgery;
    private readonly IStringLocalizer<Messages> _localizer;

    public AuthController(
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser> userManager,
        IAntiforgery antiforgery,
        IStringLocalizer<Messages> localizer)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _antiforgery = antiforgery;
        _localizer = localizer;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
            return BadRequest(new { message = _localizer["auth.username_password_required"].Value });

        var user = await _userManager.FindByNameAsync(request.Username);
        if (user is null)
            return Unauthorized(new { message = _localizer["auth.invalid_credentials"].Value });

        var result = await _signInManager.PasswordSignInAsync(user, request.Password, isPersistent: true, lockoutOnFailure: true);
        if (result.IsLockedOut)
            return Unauthorized(new { message = _localizer["auth.account_locked"].Value });
        if (!result.Succeeded)
            return Unauthorized(new { message = _localizer["auth.invalid_credentials"].Value });

        var roles = await _userManager.GetRolesAsync(user);
        return Ok(new UserInfo(user.Id, user.UserName ?? "", roles.ToArray()));
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        return Ok(new { message = _localizer["auth.logged_out"].Value });
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> Me()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null) return Unauthorized();
        var roles = await _userManager.GetRolesAsync(user);
        return Ok(new UserInfo(user.Id, user.UserName ?? "", roles.ToArray()));
    }

    [HttpGet("xsrf")]
    [Authorize]
    public IActionResult Xsrf()
    {
        var tokens = _antiforgery.GetAndStoreTokens(HttpContext);
        // XSRF-TOKEN cookie is set by antiforgery; header name is X-XSRF-TOKEN
        Response.Cookies.Append("XSRF-TOKEN", tokens.RequestToken!, new CookieOptions
        {
            HttpOnly = false,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Lax
        });
        return Ok(new { token = tokens.RequestToken });
    }
}
