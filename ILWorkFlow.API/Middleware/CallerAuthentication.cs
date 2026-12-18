// IILAuthNUser comes from the company's private auth package (not on this machine, so the build fails here).
// Add that package to ILWorkFlow.API.csproj, its `using` here, and its DI registration in Program.cs.
using ILWorkFlow.Infrastructure.Authentication;

namespace ILWorkFlow.API.Middleware;

/// <summary>
/// The API's only authentication and authorization (no ASP.NET authentication/authorization packages). On /api/*:
/// the company token's email (<c>IILAuthNUser.GetEmail()</c>) must name an Elsa user, else 401; that user's claims
/// become <c>HttpContext.User</c>; endpoints marked <see cref="ConfiguratorOnlyAttribute"/> answer 403 to non-configurators.
/// Every /api endpoint needs a user unless marked <see cref="AnonymousEndpointAttribute"/>, so a forgotten attribute
/// fails closed; on those the user is still filled in when the token's email matches one, else the caller is anonymous.
/// Runs after UseRouting (it reads the endpoint's attributes).
/// </summary>
public sealed class CallerAuthentication(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext http, IILAuthNUser authUser, ElsaUserPrincipal elsaUser)
    {
        var endpoint = http.GetEndpoint();
        // No endpoint: let routing answer 404.
        if (endpoint is null || !http.Request.Path.StartsWithSegments("/api"))
        {
            await next(http);
            return;
        }

        var anonymous = endpoint.Metadata.GetMetadata<AnonymousEndpointAttribute>() is not null;
        // Anonymous endpoints without a token (the Development login) never ask the company package for an email.
        var principal = anonymous && !http.Request.Headers.Authorization.Any()
            ? null
            : await elsaUser.FindAsync(authUser.GetEmail(), http.RequestAborted);
        if (principal is null)
        {
            if (anonymous) await next(http);
            else await ApiResultHelper.WriteErrorAsync(http, StatusCodes.Status401Unauthorized, "unauthorized", "The token's email does not match a user.");
            return;
        }

        http.User = principal;
        if (endpoint.Metadata.GetMetadata<ConfiguratorOnlyAttribute>() is not null && !Caller.From(principal).IsConfigurator)
            throw new DomainException(ErrorCode.Forbidden, "Only workflow configurators may do this.");

        await next(http);
    }
}

/// <summary>Callable by anyone: no Elsa user needed (the Development login, and /users so the first users can be created).</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AnonymousEndpointAttribute : Attribute;

/// <summary>Configurators only (permission workflows/definitions:write, see <see cref="Caller.IsConfigurator"/>): others get 403.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class ConfiguratorOnlyAttribute : Attribute;
