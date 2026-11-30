using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Elsa.Identity.Contracts;
using Elsa.Identity.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace IlWorkflow.Infrastructure.Authentication;

/// <summary>
/// Accepts an HS256 token signed with UserToken:SigningKey that identifies an Elsa Identity user by
/// "uid" (user ID), else "name", else "email" (both matched against the Elsa user name). The first one present wins.
/// The token only says WHO the caller is. Roles and permissions always come from that Elsa user;
/// claims such as "admin" or "roles" inside the token are ignored.
///
/// Three parts, top to bottom: register the scheme, replace the token's claims with the Elsa user's, and
/// route each incoming token to this scheme or to Elsa's own login handler.
/// </summary>
public static class UserTokenAuthentication
{
    public const string Scheme = "UserToken";
    private const string UserIdClaim = "uid";
    private const string UserNameClaim = "name";
    private const string EmailClaim = "email"; // Elsa users have no email field: the user name must be the email

    public static void AddUserTokenAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection("UserToken");
        var key = section["SigningKey"];
        if (string.IsNullOrWhiteSpace(key)) return; // feature off
        if (Encoding.UTF8.GetByteCount(key) < 32) throw new InvalidOperationException("UserToken:SigningKey must be at least 32 bytes for HS256.");

        services.AddAuthentication().AddJwtBearer(Scheme, options =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
                ValidateIssuerSigningKey = true, RequireSignedTokens = true, ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ValidateIssuer = !string.IsNullOrWhiteSpace(section["Issuer"]), ValidIssuer = section["Issuer"],
                ValidateAudience = !string.IsNullOrWhiteSpace(section["Audience"]), ValidAudience = section["Audience"],
                // Tokens without "exp" never expire. Keep this true outside quick local tests.
                RequireExpirationTime = section.GetValue("RequireExpiration", true), ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(30)
            };
            options.Events = new JwtBearerEvents { OnTokenValidated = UseElsaUserClaimsAsync };
        });

        // Elsa's own login tokens also carry "name"; their issuer keeps them on Elsa's handler.
        var localIssuer = configuration["Identity:Tokens:Issuer"] ?? "http://elsa.api";
        services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
        {
            var previous = options.ForwardDefaultSelector;
            options.ForwardDefaultSelector = context => IsUserToken(context.Request.Headers.Authorization.ToString(), localIssuer)
                ? Scheme
                : previous?.Invoke(context);
        });
    }

    /// <summary>After the signature is checked: find the Elsa user and replace the token's claims with that user's roles and permissions.</summary>
    private static async Task UseElsaUserClaimsAsync(TokenValidatedContext context)
    {
        var services = context.HttpContext.RequestServices;
        var ct = context.HttpContext.RequestAborted;
        var users = services.GetRequiredService<IUserProvider>();
        var uid = context.Principal!.FindFirst(UserIdClaim)?.Value;
        var name = (context.Principal!.FindFirst(UserNameClaim) ?? context.Principal.FindFirst(EmailClaim))?.Value?.Trim();
        var user = !string.IsNullOrWhiteSpace(uid) ? await users.FindAsync(new UserFilter { Id = uid }, ct)
            : !string.IsNullOrWhiteSpace(name) ? await users.FindAsync(new UserFilter { Name = name }, ct)
            : null;
        if (user is null)
        {
            context.Fail("Token uid/name/email does not match an Elsa user.");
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

    /// <summary>A token with "uid", or with "name"/"email" but not issued by Elsa's local login, belongs to this scheme.</summary>
    private static bool IsUserToken(string authorizationHeader, string localIssuer)
    {
        if (!authorizationHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return false;
        var raw = authorizationHeader[7..].Trim();
        var handler = new JwtSecurityTokenHandler();
        try
        {
            if (!handler.CanReadToken(raw)) return false;
            var token = handler.ReadJwtToken(raw);
            return token.Claims.Any(x => x.Type == UserIdClaim)
                || token.Issuer != localIssuer && token.Claims.Any(x => x.Type is UserNameClaim or EmailClaim);
        }
        catch (ArgumentException)
        {
            return false; // not a readable JWT: let Elsa's handler reject it
        }
    }
}
