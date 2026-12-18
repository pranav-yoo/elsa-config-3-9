using System.Buffers.Text;
using System.Text.Json;
using Elsa.Identity.Contracts;

namespace ILWorkFlow.Infrastructure.Authentication;

/// <summary>Development-only login for the samples and tests: checks the password against the Elsa user, then returns an
/// unsigned JWT ("alg": "none") carrying the user's "email" and an expiry, shaped like the company gateway's token so the
/// company package's IILAuthNUser.GetEmail() can read it. The API never checks signatures, the gateway does.</summary>
public sealed class UserTokenIssuer(IUserCredentialsValidator credentials) : IUserTokenIssuer
{
    public async Task<string?> IssueAsync(string name, string password, CancellationToken ct)
    {
        // Elsa matches the user name exactly. Emails are stored lowercase; the name as typed is tried first.
        var user = await credentials.ValidateAsync(name.Trim(), password, ct);
        if (user is null && name.Trim() != name.Trim().ToLowerInvariant())
            user = await credentials.ValidateAsync(name.Trim().ToLowerInvariant(), password, ct);
        if (user is null) return null;

        var payload = new Dictionary<string, object> { ["email"] = user.Name, ["exp"] = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds() };
        return $"{Part(new Dictionary<string, object> { ["alg"] = "none", ["typ"] = "JWT" })}.{Part(payload)}.";
    }

    private static string Part(object value) => Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(value));
}
