using Microsoft.AspNetCore.Mvc;
using SecureApiDemo.Models;
using SecureApiDemo.Services;

namespace SecureApiDemo.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController(
    IUserService userService,
    ITokenService tokenService,
    ILogger<AuthController> logger) : ControllerBase
{
    /// <summary>
    /// Logga in och få ett JWT-token.
    /// Demo-användare: alice/Password123! (Admin) eller bob/Password456! (User)
    /// </summary>
    [HttpPost("login")]
    public async Task<ActionResult<LoginResponse>> Login([FromBody] LoginRequest request)
    {
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
        {
            logger.LogWarning("Login-försök med tomma uppgifter från {IP}", ip);
            return BadRequest("Användarnamn och lösenord krävs.");
        }

        var (user, failReason) = await userService.ValidateCredentialsAsync(
            request.Username, request.Password, ip);

        if (user is null)
            return Unauthorized(new { error = failReason });

        var response = tokenService.GenerateToken(user);
        return Ok(response);
    }
}
