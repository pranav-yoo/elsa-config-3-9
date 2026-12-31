namespace ILWorkFlow.Contracts.Roles;

/// <summary>Create (no <paramref name="Id"/>) or edit (with it) an Elsa role: a name and its full list of permissions.</summary>
/// <param name="Permissions">Elsa permissions as "resource:verb", for example "user-tasks:claim".</param>
/// <param name="Deleted">With an id: delete that role for good (nothing else is read); refused while a user has it.</param>
public sealed record SaveRoleRequest(string? Id, string? Name, string[]? Permissions = null, bool Deleted = false);

/// <summary>An Elsa role, as POST /api/v1/roles and /roles/get return it.</summary>
public sealed record RoleResponse(string Id, string Name, string[] Permissions);

/// <summary>Body of POST /api/v1/roles/get. id: one role. Empty: every role.</summary>
public sealed record GetRolesRequest(string? Id = null);
