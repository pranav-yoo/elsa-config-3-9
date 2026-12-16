namespace ILWorkFlow.Contracts.Users;

/// <summary>Body of POST /api/v1/auth/token (Development only). <paramref name="Name"/> is the login: the user's email.</summary>
public sealed record TokenRequest(string? Name, string? Password);

/// <summary>A bearer token for the Authorization header.</summary>
public sealed record TokenResponse(string AccessToken);
