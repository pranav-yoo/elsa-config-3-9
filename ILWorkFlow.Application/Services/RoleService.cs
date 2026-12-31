using System.Security.Claims;
using Elsa.Identity.Entities;
using FluentValidation;
using ILWorkFlow.Contracts.Roles;

namespace ILWorkFlow.Application.Services;

/// <summary>Create, edit, delete and read Elsa roles (POST /api/v1/roles and /roles/get). Elsa stores them; this class only adds our rules. Configurators only (RolesController's policy).</summary>
public sealed class RoleService(IRoleInfra roles, IUserInfra users)
{
    /// <summary>Creates (no id) or updates (with id) a role. Returns the saved role, or null when it was deleted.</summary>
    public async Task<RoleResponse?> SaveAsync(ClaimsPrincipal caller, SaveRoleRequest request, CancellationToken ct)
    {
        await new SaveRoleRequestValidator(roles, users).ValidateAndThrowAsync(request, ct);

        if (request.Deleted)
        {
            await roles.DeleteAsync(request.Id!, ct);
            return null;
        }

        var role = request.Id is { Length: > 0 }
            ? (await roles.FindAsync(request.Id, ct))!
            : new Role { Id = roles.NewId(), TenantId = Caller.From(caller).Tenant };
        role.Name = request.Name!.Trim();
        role.Permissions = [.. (request.Permissions ?? []).Distinct()];

        await roles.SaveAsync(role, ct);
        return ToResponse(role);
    }

    /// <summary>One role (with <paramref name="id"/>) or every role.</summary>
    public async Task<RoleResponse[]> GetAsync(string? id, CancellationToken ct)
    {
        if (id is not null)
            return [ToResponse(await roles.FindAsync(id, ct) ?? throw new DomainException(ErrorCode.NotFound, $"Role '{id}' does not exist."))];
        return (await roles.ListAsync(ct)).OrderBy(role => role.Name).Select(ToResponse).ToArray();
    }

    private static RoleResponse ToResponse(Role role) => new(role.Id, role.Name, [.. role.Permissions]);
}
