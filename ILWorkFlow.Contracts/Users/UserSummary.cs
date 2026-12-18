namespace ILWorkFlow.Contracts.Users;

/// <summary>A user as pickers need it: the ID to store in a configuration, a name to show, the employee details and the role.</summary>
/// <param name="EmpId">Null for a user saved before employee details existed (and the development admin).</param>
/// <param name="Email">Null like <paramref name="EmpId"/>.</param>
/// <param name="Groups">The groups the user is in; only when asked for (include_groups, or groups sent on create), else null.</param>
public sealed record UserSummary(string Id, string? EmpId, string Name, string? Email, string? Role, UserGroup[]? Groups = null, string? MobileNo = null);

/// <summary>A group a user is in.</summary>
public sealed record UserGroup(string Id, string Name);
