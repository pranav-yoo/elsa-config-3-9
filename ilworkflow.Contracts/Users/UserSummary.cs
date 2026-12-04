namespace IlWorkflow.Contracts.Users;

/// <summary>An Elsa Identity user as pickers need it: the ID to store in a configuration, a name to show, and the roles.</summary>
public sealed record UserSummary(string Id, string Name, string[] Roles);
