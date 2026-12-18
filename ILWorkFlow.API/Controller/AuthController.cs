using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ILWorkFlow.API.Controller;

/// <summary>Development-only login for the samples, tests and Swagger; answers 404 outside Development, where the gateway
/// issues tokens. Not copied to the office (see MIGRATION.md).</summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/auth")]
[Produces("application/json")]
[AllowAnonymous]
public sealed class AuthController(IUserTokenIssuer issuer, IWebHostEnvironment environment) : ControllerBase
{
    /// <summary>A bearer token for a user's login (their email) and password.</summary>
    [HttpPost("token")]
    [ProducesResponseType(typeof(Result<TokenResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Token([FromBody] TokenRequest request, CancellationToken ct)
    {
        if (!environment.IsDevelopment()) return NotFound();
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrEmpty(request.Password))
            throw Errors.Validation("name and password are required.");
        // One answer for an unknown name and a wrong password, so the API never tells which logins exist.
        return await issuer.IssueAsync(request.Name, request.Password, ct) is { } token
            ? ApiResultHelper.Ok(new TokenResponse(token))
            : ApiResultHelper.Create<object?>(StatusCodes.Status401Unauthorized, null, "Wrong name or password.");
    }
}
