namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>Development login: a token shaped like the company gateway's for a user name (their email) and password.</summary>
public interface IUserTokenIssuer
{
    /// <summary>The access token, or null when the name is unknown or the password is wrong (the caller cannot tell which).</summary>
    Task<string?> IssueAsync(string name, string password, CancellationToken ct);
}
