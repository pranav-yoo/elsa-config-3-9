using Elsa.Identity.Contracts;

namespace ILWorkFlow.Infrastructure.Authentication;

public sealed class UserTokenIssuer(IUserCredentialsValidator credentials, IAccessTokenIssuer tokens) : IUserTokenIssuer
{
    public async Task<string?> IssueAsync(string name, string password, CancellationToken ct)
    {
        // Elsa matches the user name exactly. Emails are stored lowercase; a user saved before emails were logins keeps the
        // name as typed, so that is tried first.
        var user = await credentials.ValidateAsync(name.Trim(), password, ct);
        if (user is null && name.Trim() != name.Trim().ToLowerInvariant())
            user = await credentials.ValidateAsync(name.Trim().ToLowerInvariant(), password, ct);
        return user is null ? null : (await tokens.IssueTokensAsync(user, null, ct)).AccessToken;
    }
}
