namespace Venera.Api.Auth;

public record LoginRequest(string Username, string Password);
public record UserInfo(string UserId, string UserName, string[] Roles);
