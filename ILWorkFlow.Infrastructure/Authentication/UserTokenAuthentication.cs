using System.Security.Claims;
using Elsa.Identity.Contracts;
using Elsa.Identity.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ILWorkFlow.Infrastructure.Authentication;

/// <summary>
/// The API's only authentication. The company gateway in front of this API checks the token (its signature, its expiry);
/// this API must only be reachable through that gateway. Here the token only says WHO the caller is: its
/// <see cref="EmailClaim"/> claim is matched against the Elsa user name (which is the user's email). Roles and permissions
/// always come from that Elsa user; any other claim in the token is ignored.
/// </summary>
public static class UserTokenAuthentication
{
    public const string Scheme = "UserToken";

    /// <summary>The token claim that holds the user's email. Change it here if the company token names it differently.</summary>
    public const string EmailClaim = "email";

    public static void AddUserTokenAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection("UserToken");
        services.AddAuthentication(Scheme).AddJwtBearer(Scheme, options =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                // The gateway checked the signature already; we only read who the caller is.
                ValidateIssuerSigningKey = false, RequireSignedTokens = false,
                SignatureValidator = (token, _) => new JsonWebToken(token),
                ValidateIssuer = !string.IsNullOrWhiteSpace(section["Issuer"]), ValidIssuer = section["Issuer"],
                ValidateAudience = !string.IsNullOrWhiteSpace(section["Audience"]), ValidAudience = section["Audience"],
                // Tokens without "exp" never expire. Keep this true outside quick local tests.
                RequireExpirationTime = section.GetValue("RequireExpiration", true), ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(30)
            };
            options.Events = new JwtBearerEvents { OnTokenValidated = UseElsaUserClaimsAsync };
        });
    }

    /// <summary>Finds the Elsa user whose name is the token's email and replaces the token's claims with that user's id, role
    /// and permissions. No such user: 401.</summary>
    private static async Task UseElsaUserClaimsAsync(TokenValidatedContext context)
    {
        var services = context.HttpContext.RequestServices;
        var ct = context.HttpContext.RequestAborted;
        var email = context.Principal!.FindFirst(EmailClaim)?.Value?.Trim().ToLowerInvariant(); // emails are stored lowercase
        var user = string.IsNullOrEmpty(email) ? null : await services.GetRequiredService<IUserProvider>().FindAsync(new UserFilter { Name = email }, ct);
        if (user is null)
        {
            context.Fail($"The token's \"{EmailClaim}\" claim does not match a user.");
            return;
        }

        var roles = await services.GetRequiredService<IRoleProvider>().FindManyAsync(new RoleFilter { Ids = user.Roles }, ct);
        var claims = new List<Claim>
        {
            new("sub", user.Id), new(ClaimTypes.NameIdentifier, user.Id),
            new("name", user.Name), new(ClaimTypes.Name, user.Name)
        };
        foreach (var role in user.Roles) claims.Add(new(ClaimTypes.Role, role));
        foreach (var permission in roles.SelectMany(x => x.Permissions).Distinct(StringComparer.Ordinal)) claims.Add(new("permissions", permission));
        context.Principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme, ClaimTypes.Name, ClaimTypes.Role));
    }
}
