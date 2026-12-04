using System.Security.Claims;
using Elsa.Identity.Contracts;
using Elsa.Identity.Entities;
using Elsa.Identity.Models;
using Elsa.Workflows;
using FluentValidation;
using IlWorkflow.Contracts.Roles;

namespace IlWorkflow.Infrastructure.Roles;

/// <summary>Create, edit and read Elsa roles (POST and GET /api/v1/roles). Elsa stores them; this class only adds our rules. Configurators only.</summary>
public sealed class RoleService(IRoleStore roles, IIdentityGenerator ids)
{
    /// <summary>Creates (no id) or updates (with id) a role.</summary>
    public async Task<RoleResponse> SaveAsync(ClaimsPrincipal caller, SaveRoleRequest request, CancellationToken ct)
    {
        RequireConfigurator(caller);
        var callerRoles = caller.FindAll(ClaimTypes.Role).Select(claim => claim.Value).ToArray();
        await new SaveRoleRequestValidator(roles, callerRoles).ValidateAndThrowAsync(request, ct);

        var role = request.Id is { Length: > 0 }
            ? (await roles.FindAsync(new RoleFilter { Id = request.Id }, ct))!
            : new Role { Id = ids.GenerateId(), TenantId = caller.FindFirstValue("tenant") ?? "" };
        role.Name = request.Name!.Trim();
        role.Permissions = [.. (request.Permissions ?? []).Distinct()];

        await roles.SaveAsync(role, ct);
        return ToResponse(role);
    }

    /// <summary>One role (with <paramref name="id"/>) or every role.</summary>
    public async Task<RoleResponse[]> GetAsync(ClaimsPrincipal caller, string? id, CancellationToken ct)
    {
        RequireConfigurator(caller);
        if (id is not null)
            return [ToResponse(await roles.FindAsync(new RoleFilter { Id = id }, ct) ?? throw new ApiException(404, $"Role '{id}' does not exist."))];
        return (await roles.FindManyAsync(new RoleFilter(), ct)).OrderBy(role => role.Name).Select(ToResponse).ToArray();
    }

    private static RoleResponse ToResponse(Role role) => new(role.Id, role.Name, [.. role.Permissions]);

    private static void RequireConfigurator(ClaimsPrincipal caller)
    {
        if (!PermissionChecks.IsConfigurator(caller)) throw new ApiException(403, "Only configurators can manage roles.");
    }
}
