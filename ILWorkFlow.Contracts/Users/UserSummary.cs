namespace ILWorkFlow.Contracts.Users;

/// <summary>An Elsa Identity user as pickers need it: the ID to store in a configuration, a name to show, and the role.</summary>
/// <param name="Groups">The groups the user is in; only when asked for (include_groups, or groups sent on create), else null.</param>
public sealed record UserSummary(string Id, string Name, string? Role, UserGroup[]? Groups = null);

/// <summary>A group a user is in.</summary>
public sealed record UserGroup(string Id, string Name);
