namespace IlWorkflow.Contracts.Roles;

/// <summary>Create (no <paramref name="Id"/>) or edit (with it) an Elsa role: a name and its full list of permissions.</summary>
/// <param name="Permissions">Elsa permissions as "resource:verb", for example "user-tasks:claim".</param>
public sealed record SaveRoleRequest(string? Id, string? Name, string[]? Permissions = null);

/// <summary>An Elsa role, as POST and GET /api/v1/roles return it.</summary>
public sealed record RoleResponse(string Id, string Name, string[] Permissions);
