namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>Signs a token for a user name and password (Elsa's checks and Elsa's signing key, as Elsa's own login does).</summary>
public interface IUserTokenIssuer
{
    /// <summary>The access token, or null when the name is unknown or the password is wrong (the caller cannot tell which).</summary>
    Task<string?> IssueAsync(string name, string password, CancellationToken ct);
}
