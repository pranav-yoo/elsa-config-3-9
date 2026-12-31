using Elsa.Identity.Contracts;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ILWorkFlow.Infrastructure.Authentication;

/// <summary>Development-only login for the samples and tests: checks the password against the Elsa user, then returns a token
/// shaped like the company gateway's (the <see cref="UserTokenAuthentication.EmailClaim"/> claim and an expiry). It is not
/// signed: the API never checks signatures, the gateway does.</summary>
public sealed class UserTokenIssuer(IUserCredentialsValidator credentials) : IUserTokenIssuer
{
    public async Task<string?> IssueAsync(string name, string password, CancellationToken ct)
    {
        // Elsa matches the user name exactly. Emails are stored lowercase; the name as typed is tried first.
        var user = await credentials.ValidateAsync(name.Trim(), password, ct);
        if (user is null && name.Trim() != name.Trim().ToLowerInvariant())
            user = await credentials.ValidateAsync(name.Trim().ToLowerInvariant(), password, ct);
        return user is null ? null : new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Claims = new Dictionary<string, object> { [UserTokenAuthentication.EmailClaim] = user.Name },
            Expires = DateTime.UtcNow.AddHours(1)
        });
    }
}
